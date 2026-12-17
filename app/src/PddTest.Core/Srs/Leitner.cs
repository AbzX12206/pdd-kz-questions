using System;
using System.Collections.Generic;
using System.Linq;

namespace PddTest.Core.Srs
{
    /// <summary>Per-question learning state (one row of question_state).</summary>
    public sealed class QuestionState
    {
        public string QuestionId { get; set; } = "";

        /// <summary>Leitner box 1..5. 0 means "never answered wrong" (not in the review system).</summary>
        public int Box { get; set; }

        public DateTime? Due { get; set; }
        public int Errors { get; set; }
        public int Corrects { get; set; }
        public DateTime? LastAnsweredUtc { get; set; }
        public bool? LastCorrect { get; set; }

        public bool InReview => Box > 0;

        public QuestionState Clone() => (QuestionState)MemberwiseClone();
    }

    /// <summary>
    /// Leitner scheme with 5 boxes: review today, in 1, 3, 7 and 21 days.
    /// A wrong answer puts the question into box 1 (due today); a right answer moves it one box up.
    /// </summary>
    public static class Leitner
    {
        public const int Boxes = 5;

        /// <summary>Days until the next review for boxes 1..5.</summary>
        public static readonly IReadOnlyList<int> IntervalDays = new[] { 0, 1, 3, 7, 21 };

        public static QuestionState Apply(QuestionState? state, string questionId, bool correct, DateTime today, DateTime nowUtc)
        {
            var s = state?.Clone() ?? new QuestionState { QuestionId = questionId };
            s.QuestionId = questionId;
            s.LastAnsweredUtc = nowUtc;
            s.LastCorrect = correct;
            today = today.Date;

            if (!correct)
            {
                s.Errors++;
                s.Box = 1;
                s.Due = today;
                return s;
            }

            s.Corrects++;
            if (s.Box == 0) return s; // never wrong: stays outside the review system
            if (s.Due.HasValue && s.Due.Value.Date > today) return s; // not due yet: a right answer does not promote early
            s.Box = Math.Min(Boxes, s.Box + 1);
            s.Due = today.AddDays(IntervalDays[s.Box - 1]);
            return s;
        }

        public static bool IsDue(QuestionState s, DateTime today)
            => s.Box > 0 && (!s.Due.HasValue || s.Due.Value.Date <= today.Date);

        /// <summary>Due questions, lowest box first, then oldest due date.</summary>
        public static IReadOnlyList<QuestionState> Due(IEnumerable<QuestionState> states, DateTime today)
            => states.Where(s => IsDue(s, today))
                .OrderBy(s => s.Box)
                .ThenBy(s => s.Due ?? DateTime.MinValue)
                .ThenByDescending(s => s.Errors)
                .ToList();

        public static int[] CountByBox(IEnumerable<QuestionState> states)
        {
            var counts = new int[Boxes];
            foreach (var s in states)
                if (s.Box >= 1 && s.Box <= Boxes) counts[s.Box - 1]++;
            return counts;
        }
    }
}
