using System;
using System.Collections.Generic;
using System.Linq;
using PddTest.Core.Common;
using PddTest.Core.Srs;
using PddTest.Core.Storage;

namespace PddTest.Core.Signs
{
    public sealed class SignStats
    {
        public int Answers { get; set; }
        public int Correct { get; set; }
        public double Accuracy => Answers == 0 ? 0 : 100.0 * Correct / Answers;
        public int Seen { get; set; }
        public int Eligible { get; set; }
        public int Due { get; set; }
        public int InReview { get; set; }
    }

    /// <summary>
    /// "Белгіні тап" sessions, answers and Leitner review. Same rules as questions (wrong → box 1 due today,
    /// right when due → next box), stored apart in sign_answers / sign_state.
    /// </summary>
    public sealed class SignStudyService
    {
        private readonly Func<SignCatalog> _catalog;
        private readonly ProgressStore _store;
        private readonly IClock _clock;
        private readonly Random _rng;

        public SignStudyService(Func<SignCatalog> catalog, ProgressStore store, IClock clock, Random? rng = null)
        {
            _catalog = catalog;
            _store = store;
            _clock = clock;
            _rng = rng ?? new Random();
        }

        public SignCatalog Catalog => _catalog();

        public int EligibleCount => SignQuizBuilder.Eligible(Catalog).Count;

        public IReadOnlyList<SignTask> CreatePractice(int optionCount, int? limit = null)
            => SignQuizBuilder.BuildSession(Catalog, null, optionCount, _rng, limit);

        /// <summary>Signs due for review (only ones that can still be asked).</summary>
        public IReadOnlyList<SignRecord> DueItems()
        {
            var cat = Catalog;
            var eligible = new HashSet<string>(SignQuizBuilder.Eligible(cat).Select(r => r.Key), StringComparer.Ordinal);
            return Leitner.Due(_store.GetAllSignStates().Where(s => eligible.Contains(s.QuestionId)), _clock.Today)
                .Select(s => cat.Find(s.QuestionId)!)
                .ToList();
        }

        public IReadOnlyList<SignTask> CreateErrors(int optionCount)
            => SignQuizBuilder.BuildSession(Catalog, DueItems(), optionCount, _rng);

        /// <summary>Records the first answer to a task. Returns true when it is right.</summary>
        public bool Answer(SignTask task, int chosenIndex)
        {
            var chosen = task.Options[chosenIndex];
            bool ok = chosen.Key == task.Answer.Key;
            var key = task.Answer.Key;
            var state = Leitner.Apply(_store.GetSignState(key), key, ok, _clock.Today, _clock.UtcNow);
            _store.RecordSignAnswer(new SignAnswerRecord
            {
                ItemKey = key,
                Task = task.Type == SignTaskType.PictureToName ? "picture_to_name" : "name_to_picture",
                ChosenKey = chosen.Key,
                Correct = ok,
                AnsweredAtUtc = _clock.UtcNow,
            }, state);
            return ok;
        }

        public SignStats Stats()
        {
            var cat = Catalog;
            var eligible = new HashSet<string>(SignQuizBuilder.Eligible(cat).Select(r => r.Key), StringComparer.Ordinal);
            var answers = _store.GetSignAnswers().Where(a => cat.Find(a.ItemKey) != null).ToList();
            var states = _store.GetAllSignStates().Where(s => eligible.Contains(s.QuestionId)).ToList();
            return new SignStats
            {
                Answers = answers.Count,
                Correct = answers.Count(a => a.Correct),
                Seen = answers.Select(a => a.ItemKey).Distinct().Count(),
                Eligible = eligible.Count,
                Due = Leitner.Due(states, _clock.Today).Count,
                InReview = Leitner.CountByBox(states).Sum(),
            };
        }
    }
}
