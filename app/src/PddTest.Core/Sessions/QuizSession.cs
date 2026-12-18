using System;
using System.Collections.Generic;
using System.Linq;
using PddTest.Core.Common;
using PddTest.Core.Options;
using PddTest.Core.Questions;

namespace PddTest.Core.Sessions
{
    public enum QuizMode
    {
        Exam,
        Practice,
        Errors,
        Marathon,
        Favorites,
        Search,
        Review,
    }

    public sealed class QuizItem
    {
        internal QuizItem(Question question, OptionOrder order)
        {
            Question = question;
            Order = order;
        }

        public Question Question { get; }
        public OptionOrder Order { get; }

        /// <summary>Chosen option as an index into the original data (not the display index).</summary>
        public int? SelectedOriginal { get; internal set; }

        public int? SelectedDisplay => SelectedOriginal.HasValue ? Order.ToDisplay(SelectedOriginal.Value) : (int?)null;
        public bool Flagged { get; internal set; }
        public bool IsAnswered => SelectedOriginal.HasValue;
        public bool? IsCorrect => SelectedOriginal.HasValue ? SelectedOriginal.Value == Question.Correct : (bool?)null;
    }

    public sealed class AnswerOutcome
    {
        public AnswerOutcome(QuizItem item, bool isCorrect, bool isFirstAnswer)
        {
            Item = item;
            IsCorrect = isCorrect;
            IsFirstAnswer = isFirstAnswer;
        }

        public QuizItem Item { get; }
        public bool IsCorrect { get; }
        public bool IsFirstAnswer { get; }
    }

    /// <summary>
    /// State of one run through a list of questions: answers, flags, current position and time.
    /// Used by every mode. In the exam answers can be changed until the end and no feedback is shown;
    /// in the other modes the first answer is final and feedback is shown at once.
    /// </summary>
    public sealed class QuizSession
    {
        private readonly IClock _clock;
        private double _elapsedBefore; // seconds accumulated before the current run
        private DateTime? _runningSince;

        public QuizSession(QuizMode mode, IReadOnlyList<(Question q, OptionOrder order)> items, IClock clock, TimeSpan? timeLimit = null)
        {
            Mode = mode;
            _clock = clock;
            Items = items.Select(i => new QuizItem(i.q, i.order)).ToList();
            TimeLimit = timeLimit;
            StartedAtUtc = clock.UtcNow;
            _runningSince = clock.UtcNow;
        }

        public QuizMode Mode { get; }
        public IReadOnlyList<QuizItem> Items { get; }
        public int CurrentIndex { get; private set; }
        public QuizItem? Current => Items.Count == 0 ? null : Items[CurrentIndex];
        public TimeSpan? TimeLimit { get; }
        public DateTime StartedAtUtc { get; private set; }
        public bool IsFinished { get; private set; }

        /// <summary>Exam hides correctness until the end and lets answers change.</summary>
        public bool IsExam => Mode == QuizMode.Exam;

        public bool ShowsFeedback => !IsExam || IsFinished;

        public long AttemptId { get; set; }

        public int AnsweredCount => Items.Count(i => i.IsAnswered);
        public int CorrectCount => Items.Count(i => i.IsCorrect == true);
        public int FlaggedCount => Items.Count(i => i.Flagged);

        public TimeSpan Elapsed
        {
            get
            {
                double s = _elapsedBefore;
                if (_runningSince.HasValue) s += Math.Max(0, (_clock.UtcNow - _runningSince.Value).TotalSeconds);
                return TimeSpan.FromSeconds(s);
            }
        }

        public TimeSpan? Remaining => TimeLimit.HasValue ? (TimeSpan?)TimeSpan.FromSeconds(Math.Max(0, (TimeLimit.Value - Elapsed).TotalSeconds)) : null;

        public bool IsTimeUp => TimeLimit.HasValue && Elapsed >= TimeLimit.Value;

        public bool IsPaused => !_runningSince.HasValue;

        public void Pause()
        {
            if (!_runningSince.HasValue) return;
            _elapsedBefore = Elapsed.TotalSeconds;
            _runningSince = null;
        }

        public void Resume()
        {
            if (IsFinished || _runningSince.HasValue) return;
            _runningSince = _clock.UtcNow;
        }

        /// <summary>Records an answer by display index. Returns null if the answer is not accepted.</summary>
        public AnswerOutcome? Answer(int displayIndex)
        {
            var item = Current;
            if (item == null || IsFinished) return null;
            if (displayIndex < 0 || displayIndex >= item.Order.Order.Count) return null;
            if (IsExam && IsTimeUp) return null;
            if (!IsExam && item.IsAnswered) return null; // first answer is final outside the exam

            bool first = !item.IsAnswered;
            item.SelectedOriginal = item.Order.ToOriginal(displayIndex);
            return new AnswerOutcome(item, item.IsCorrect == true, first);
        }

        public bool CanGoNext => CurrentIndex < Items.Count - 1;
        public bool CanGoPrevious => CurrentIndex > 0;

        public bool Next()
        {
            if (!CanGoNext) return false;
            CurrentIndex++;
            return true;
        }

        public bool Previous()
        {
            if (!CanGoPrevious) return false;
            CurrentIndex--;
            return true;
        }

        public bool GoTo(int index)
        {
            if (index < 0 || index >= Items.Count) return false;
            CurrentIndex = index;
            return true;
        }

        /// <summary>Next unanswered question after the current one (wrapping), or -1.</summary>
        public int NextUnanswered()
        {
            for (int k = 1; k <= Items.Count; k++)
            {
                int i = (CurrentIndex + k) % Items.Count;
                if (!Items[i].IsAnswered) return i;
            }
            return -1;
        }

        public void ToggleFlag()
        {
            if (Current != null && !IsFinished) Current.Flagged = !Current.Flagged;
        }

        public void Finish()
        {
            if (IsFinished) return;
            Pause();
            IsFinished = true;
        }

        public QuizResult GetResult(double passPercent)
            => QuizResult.From(this, passPercent);

        public SessionSnapshot ToSnapshot() => new SessionSnapshot
        {
            Mode = Mode,
            AttemptId = AttemptId,
            StartedAtUtc = StartedAtUtc,
            ElapsedSeconds = Elapsed.TotalSeconds,
            TimeLimitSeconds = TimeLimit?.TotalSeconds,
            CurrentIndex = CurrentIndex,
            Items = Items.Select(i => new SnapshotItem
            {
                Id = i.Question.Id,
                Order = i.Order.Order.ToList(),
                Selected = i.SelectedOriginal,
                Flagged = i.Flagged,
            }).ToList(),
        };

        /// <summary>
        /// Finished copy of some items of a session (same option order and chosen answers) for reviewing mistakes.
        /// </summary>
        public static QuizSession ReviewOf(QuizSession source, IEnumerable<int> indexes, IClock clock)
        {
            var picked = indexes.Where(i => i >= 0 && i < source.Items.Count).Select(i => source.Items[i]).ToList();
            var s = new QuizSession(QuizMode.Review, picked.Select(i => (i.Question, i.Order)).ToList(), clock);
            for (int i = 0; i < picked.Count; i++)
            {
                s.Items[i].SelectedOriginal = picked[i].SelectedOriginal;
                s.Items[i].Flagged = picked[i].Flagged;
            }
            s.Finish();
            return s;
        }

        /// <summary>Rebuilds a session from a snapshot. Questions missing from the current base are dropped.</summary>
        public static QuizSession? FromSnapshot(SessionSnapshot snap, QuestionBank bank, OptionShuffler shuffler, IClock clock)
        {
            if (snap?.Items == null) return null;
            var items = new List<(Question, OptionOrder)>();
            var states = new List<SnapshotItem>();
            foreach (var it in snap.Items)
            {
                var q = it.Id == null ? null : bank.Find(it.Id);
                if (q == null) continue;
                items.Add((q, shuffler.Restore(q, it.Order)));
                states.Add(it);
            }
            if (items.Count == 0) return null;

            var limit = snap.TimeLimitSeconds.HasValue ? TimeSpan.FromSeconds(snap.TimeLimitSeconds.Value) : (TimeSpan?)null;
            var s = new QuizSession(snap.Mode, items, clock, limit)
            {
                AttemptId = snap.AttemptId,
            };
            s.StartedAtUtc = snap.StartedAtUtc;
            s._elapsedBefore = Math.Max(0, snap.ElapsedSeconds);
            s._runningSince = clock.UtcNow;
            for (int i = 0; i < states.Count; i++)
            {
                var sel = states[i].Selected;
                if (sel.HasValue && sel.Value >= 0 && sel.Value < s.Items[i].Question.Options.Count)
                    s.Items[i].SelectedOriginal = sel;
                s.Items[i].Flagged = states[i].Flagged;
            }
            s.CurrentIndex = Math.Max(0, Math.Min(snap.CurrentIndex, s.Items.Count - 1));
            return s;
        }
    }

    public sealed class SessionSnapshot
    {
        public QuizMode Mode { get; set; }
        public long AttemptId { get; set; }
        public DateTime StartedAtUtc { get; set; }
        public double ElapsedSeconds { get; set; }
        public double? TimeLimitSeconds { get; set; }
        public int CurrentIndex { get; set; }
        public List<SnapshotItem> Items { get; set; } = new List<SnapshotItem>();
    }

    public sealed class SnapshotItem
    {
        public string? Id { get; set; }
        public List<int>? Order { get; set; }
        public int? Selected { get; set; }
        public bool Flagged { get; set; }
    }
}
