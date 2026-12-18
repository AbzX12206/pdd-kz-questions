using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PddTest.Core.Common;
using PddTest.Core.Exam;
using PddTest.Core.Options;
using PddTest.Core.Questions;
using PddTest.Core.Srs;
using PddTest.Core.Storage;

namespace PddTest.Core.Sessions
{
    public sealed class MarathonState
    {
        public List<string> Order { get; set; } = new List<string>();
        public int Position { get; set; }
    }

    /// <summary>Everything a study mode needs: building sessions, saving answers, exam recovery, marathon position.</summary>
    public sealed class StudyService
    {
        public const string ExamMode = "exam";
        private const string MarathonKey = "marathon";

        private readonly Func<QuestionBank> _bank;
        private readonly ProgressStore _store;
        private readonly Func<AppSettings> _settings;
        private readonly Func<OptionShuffler> _shuffler;
        private readonly Func<IReadOnlyDictionary<string, double>> _topicWeights;
        private readonly IClock _clock;
        private readonly Random _rng;

        public StudyService(
            Func<QuestionBank> bank,
            ProgressStore store,
            Func<AppSettings> settings,
            Func<OptionShuffler> shuffler,
            Func<IReadOnlyDictionary<string, double>> topicWeights,
            IClock clock,
            Random? rng = null)
        {
            _bank = bank;
            _store = store;
            _settings = settings;
            _shuffler = shuffler;
            _topicWeights = topicWeights;
            _clock = clock;
            _rng = rng ?? new Random();
        }

        public QuestionBank Bank => _bank();
        public ProgressStore Store => _store;

        public static string ModeKey(QuizMode mode) => mode.ToString().ToLowerInvariant();

        // ---------- building sessions ----------

        /// <summary>Questions allowed in the exam: status ok, and (unless enabled) no needs_image question without user media.</summary>
        public IReadOnlyList<Question> ExamPool(ISet<string> questionsWithMedia)
        {
            var s = _settings();
            return Bank.OkQuestions
                .Where(q => !q.NeedsImage || s.ExamIncludeWithoutImage || questionsWithMedia.Contains(q.Id))
                .ToList();
        }

        public QuizSession CreateExam(ISet<string> questionsWithMedia)
        {
            var s = _settings();
            var picked = ExamBuilder.Build(ExamPool(questionsWithMedia), s.ExamQuestionCount, _topicWeights(), _rng);
            var session = Create(QuizMode.Exam, picked, TimeSpan.FromMinutes(s.ExamMinutes));
            session.AttemptId = _store.StartAttempt(ExamMode, session.Items.Count, _clock.UtcNow, Serialize(session.ToSnapshot()));
            return session;
        }

        public QuizSession CreatePractice(IEnumerable<string> topics, IEnumerable<int> difficulties, bool shuffleQuestions = true, int? limit = null)
        {
            var t = new HashSet<string>(topics);
            var d = new HashSet<int>(difficulties);
            IEnumerable<Question> qs = Bank.OkQuestions.Where(q => (t.Count == 0 || t.Contains(q.Topic)) && (d.Count == 0 || d.Contains(q.Difficulty)));
            var list = shuffleQuestions ? Shuffle(qs.ToList()) : qs.ToList();
            if (limit.HasValue) list = list.Take(limit.Value).ToList();
            return Create(QuizMode.Practice, list, null);
        }

        /// <summary>Due Leitner reviews (questions from the current base with status ok).</summary>
        public QuizSession CreateErrors(int? limit = null)
        {
            var due = Leitner.Due(_store.GetAllStates(), _clock.Today)
                .Select(st => Bank.Find(st.QuestionId))
                .Where(q => q != null && q.IsOk)
                .Select(q => q!)
                .ToList();
            if (limit.HasValue) due = due.Take(limit.Value).ToList();
            return Create(QuizMode.Errors, due, null);
        }

        public int CountDueErrors()
            => Leitner.Due(_store.GetAllStates(), _clock.Today).Count(st => Bank.Find(st.QuestionId)?.IsOk == true);

        public QuizSession CreateFavorites()
        {
            var qs = _store.GetFavorites().Select(Bank.Find).Where(q => q != null).Select(q => q!).ToList();
            return Create(QuizMode.Favorites, qs, null);
        }

        public QuizSession CreateFromQuestions(QuizMode mode, IReadOnlyList<Question> questions, int startIndex = 0)
        {
            var s = Create(mode, questions, null);
            s.GoTo(startIndex);
            return s;
        }

        /// <summary>All ok questions in a stored random order; continues where the user stopped.</summary>
        public QuizSession CreateMarathon(bool restart)
        {
            var state = restart ? null : _store.GetJson<MarathonState>(MarathonKey);
            var ok = Bank.OkQuestions;
            List<Question> order;
            if (state == null || state.Order.Count == 0)
            {
                order = Shuffle(ok.ToList());
                state = new MarathonState { Order = order.Select(q => q.Id).ToList(), Position = 0 };
            }
            else
            {
                var okIds = new HashSet<string>(ok.Select(q => q.Id));
                var stored = state.Order.Where(okIds.Contains).ToList();
                var storedSet = new HashSet<string>(stored);
                // Questions added by a database update go to the end in random order.
                var added = Shuffle(ok.Where(q => !storedSet.Contains(q.Id)).ToList());
                order = stored.Select(id => Bank.Find(id)!).Concat(added).ToList();
                var currentId = state.Position >= 0 && state.Position < state.Order.Count ? state.Order[state.Position] : null;
                int pos = currentId == null ? 0 : stored.IndexOf(currentId);
                state = new MarathonState { Order = order.Select(q => q.Id).ToList(), Position = Math.Max(0, pos) };
            }
            _store.SetJson(MarathonKey, state);
            var session = Create(QuizMode.Marathon, order, null);
            session.GoTo(state.Position);
            return session;
        }

        public MarathonState? GetMarathonState() => _store.GetJson<MarathonState>(MarathonKey);

        public void SaveMarathonPosition(QuizSession session)
        {
            if (session.Mode != QuizMode.Marathon) return;
            _store.SetJson(MarathonKey, new MarathonState
            {
                Order = session.Items.Select(i => i.Question.Id).ToList(),
                Position = session.CurrentIndex,
            });
        }

        private QuizSession Create(QuizMode mode, IReadOnlyList<Question> questions, TimeSpan? limit)
        {
            var shuffler = _shuffler();
            bool shuffle = _settings().ShuffleOptions;
            var items = questions.Select(q => (q, shuffler.Shuffle(q, _rng, shuffle))).ToList();
            return new QuizSession(mode, items, _clock, limit);
        }

        private List<T> Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }

        // ---------- answers ----------

        /// <summary>
        /// Saves an answer right away. Outside the exam it is recorded and the Leitner state updated;
        /// in the exam only the session state is saved (answers count when the exam is finished).
        /// </summary>
        public void OnAnswered(QuizSession session, AnswerOutcome outcome)
        {
            if (session.IsExam)
            {
                SaveExamState(session);
                return;
            }
            if (!outcome.IsFirstAnswer) return;
            Record(session, outcome.Item);
        }

        private void Record(QuizSession session, QuizItem item)
        {
            if (!item.SelectedOriginal.HasValue) return;
            var q = item.Question;
            var state = Leitner.Apply(_store.GetState(q.Id), q.Id, item.IsCorrect == true, _clock.Today, _clock.UtcNow);
            _store.RecordAnswer(new AnswerRecord
            {
                AttemptId = session.AttemptId,
                Mode = ModeKey(session.Mode),
                QuestionId = q.Id,
                Chosen = item.SelectedOriginal.Value,
                Correct = item.IsCorrect == true,
                AnsweredAtUtc = _clock.UtcNow,
            }, state);
        }

        public void SaveExamState(QuizSession session)
        {
            if (!session.IsExam || session.AttemptId == 0 || session.IsFinished) return;
            _store.UpdateAttemptState(session.AttemptId, Serialize(session.ToSnapshot()));
        }

        public QuizResult FinishExam(QuizSession session)
        {
            session.Finish();
            var result = session.GetResult(_settings().PassPercent);
            foreach (var item in session.Items)
                Record(session, item);
            if (session.AttemptId != 0)
                _store.FinishAttempt(session.AttemptId, _clock.UtcNow, result.Total, result.Correct, result.Percent, result.Passed, result.Duration.TotalSeconds);
            return result;
        }

        public void AbandonExam(QuizSession session)
        {
            if (session.AttemptId != 0) _store.AbandonAttempt(session.AttemptId);
        }

        /// <summary>An exam left unfinished (crash or closing the app), restored with its time.</summary>
        public QuizSession? RestoreActiveExam()
        {
            var a = _store.GetActiveAttempt(ExamMode);
            if (a?.StateJson == null) return null;
            SessionSnapshot? snap;
            try { snap = JsonSerializer.Deserialize<SessionSnapshot>(a.StateJson, Json.Options); }
            catch (JsonException) { snap = null; }
            var s = snap == null ? null : QuizSession.FromSnapshot(snap, Bank, _shuffler(), _clock);
            if (s == null)
            {
                _store.AbandonAttempt(a.Id);
                return null;
            }
            s.AttemptId = a.Id;
            return s;
        }

        public bool HasActiveExam() => _store.GetActiveAttempt(ExamMode) != null;

        private static string Serialize(SessionSnapshot s) => JsonSerializer.Serialize(s, Json.Options);
    }
}
