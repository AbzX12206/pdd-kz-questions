using System;
using System.Linq;
using PddTest.Core.Srs;
using Xunit;

namespace PddTest.Core.Tests
{
    public class LeitnerTests
    {
        private static readonly DateTime Today = new DateTime(2026, 12, 17);

        [Fact]
        public void Wrong_answer_goes_to_box_1_due_today()
        {
            var s = Leitner.Apply(null, "q", false, Today, DateTime.UtcNow);
            Assert.Equal(1, s.Box);
            Assert.Equal(Today, s.Due);
            Assert.Equal(1, s.Errors);
            Assert.True(Leitner.IsDue(s, Today));
        }

        [Fact]
        public void Right_answers_move_through_boxes_with_1_3_7_21_days()
        {
            var s = Leitner.Apply(null, "q", false, Today, DateTime.UtcNow);
            var day = Today;
            var expected = new[] { 1, 3, 7, 21 };
            for (int i = 0; i < 4; i++)
            {
                s = Leitner.Apply(s, "q", true, day, DateTime.UtcNow);
                Assert.Equal(i + 2, s.Box);
                Assert.Equal(day.AddDays(expected[i]), s.Due);
                day = s.Due!.Value;
            }
            s = Leitner.Apply(s, "q", true, day, DateTime.UtcNow);
            Assert.Equal(5, s.Box); // stays in the last box
            Assert.Equal(day.AddDays(21), s.Due);
        }

        [Fact]
        public void Wrong_answer_in_any_box_returns_to_box_1()
        {
            var s = new QuestionState { QuestionId = "q", Box = 4, Due = Today, Errors = 1 };
            s = Leitner.Apply(s, "q", false, Today, DateTime.UtcNow);
            Assert.Equal(1, s.Box);
            Assert.Equal(2, s.Errors);
        }

        [Fact]
        public void Right_answer_before_due_does_not_promote()
        {
            var s = new QuestionState { QuestionId = "q", Box = 2, Due = Today.AddDays(1) };
            s = Leitner.Apply(s, "q", true, Today, DateTime.UtcNow);
            Assert.Equal(2, s.Box);
            Assert.Equal(1, s.Corrects);
        }

        [Fact]
        public void Never_wrong_questions_stay_out_of_review()
        {
            var s = Leitner.Apply(null, "q", true, Today, DateTime.UtcNow);
            Assert.Equal(0, s.Box);
            Assert.False(Leitner.IsDue(s, Today));
        }

        [Fact]
        public void Due_list_orders_by_box_and_counts_boxes()
        {
            var states = new[]
            {
                new QuestionState { QuestionId = "a", Box = 3, Due = Today.AddDays(-1) },
                new QuestionState { QuestionId = "b", Box = 1, Due = Today },
                new QuestionState { QuestionId = "c", Box = 2, Due = Today.AddDays(2) },
                new QuestionState { QuestionId = "d", Box = 0 },
            };
            Assert.Equal(new[] { "b", "a" }, Leitner.Due(states, Today).Select(s => s.QuestionId));
            Assert.Equal(new[] { 1, 1, 1, 0, 0 }, Leitner.CountByBox(states));
        }
    }
}
