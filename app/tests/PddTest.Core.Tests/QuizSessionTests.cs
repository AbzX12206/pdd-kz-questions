using System;
using System.Linq;
using System.Text.Json;
using PddTest.Core.Common;
using PddTest.Core.Options;
using PddTest.Core.Questions;
using PddTest.Core.Sessions;
using Xunit;

namespace PddTest.Core.Tests
{
    /// <summary>The logic behind the question screen view model: navigation, timer, navigator states, answers.</summary>
    public class QuizSessionTests
    {
        private static readonly OptionShuffler Shuffler = new OptionShuffler(DataConfig.DefaultPinnedMarkers);

        private static QuizSession Make(QuizMode mode, int count, ManualClock clock, TimeSpan? limit = null)
        {
            var qs = Enumerable.Range(0, count).Select(i => TestData.Q("q" + i, correct: i % 4)).ToList();
            return new QuizSession(mode, qs.Select(q => (q, Shuffler.Shuffle(q, new Random(1)))).ToList(), clock, limit);
        }

        [Fact]
        public void Navigation_stays_in_range()
        {
            var s = Make(QuizMode.Practice, 3, new ManualClock(DateTime.UtcNow));
            Assert.False(s.Previous());
            Assert.True(s.Next());
            Assert.True(s.Next());
            Assert.False(s.Next());
            Assert.Equal(2, s.CurrentIndex);
            Assert.True(s.GoTo(0));
            Assert.False(s.GoTo(3));
            Assert.False(s.GoTo(-1));
        }

        [Fact]
        public void Practice_first_answer_is_final_and_feedback_is_shown()
        {
            var s = Make(QuizMode.Practice, 2, new ManualClock(DateTime.UtcNow));
            var item = s.Current!;
            var o = s.Answer(item.Order.CorrectDisplay)!;
            Assert.True(o.IsCorrect);
            Assert.True(o.IsFirstAnswer);
            Assert.Null(s.Answer((item.Order.CorrectDisplay + 1) % 4));
            Assert.True(item.IsCorrect);
            Assert.True(s.ShowsFeedback);
        }

        [Fact]
        public void Exam_allows_changing_answers_and_hides_feedback_until_finish()
        {
            var s = Make(QuizMode.Exam, 2, new ManualClock(DateTime.UtcNow), TimeSpan.FromMinutes(40));
            var item = s.Current!;
            int wrong = (item.Order.CorrectDisplay + 1) % 4;
            Assert.False(s.Answer(wrong)!.IsCorrect);
            Assert.False(s.ShowsFeedback);
            var o = s.Answer(item.Order.CorrectDisplay)!;
            Assert.True(o.IsCorrect);
            Assert.False(o.IsFirstAnswer);
            s.Finish();
            Assert.True(s.ShowsFeedback);
            Assert.Null(s.Answer(wrong));
        }

        [Fact]
        public void Answer_is_stored_as_original_index()
        {
            var s = Make(QuizMode.Practice, 1, new ManualClock(DateTime.UtcNow));
            var item = s.Current!;
            s.Answer(2);
            Assert.Equal(item.Order.Order[2], item.SelectedOriginal);
            Assert.Equal(2, item.SelectedDisplay);
        }

        [Fact]
        public void Timer_counts_down_and_blocks_answers_when_time_is_up()
        {
            var clock = new ManualClock(new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc));
            var s = Make(QuizMode.Exam, 3, clock, TimeSpan.FromMinutes(1));
            Assert.Equal(TimeSpan.FromMinutes(1), s.Remaining);
            clock.Advance(TimeSpan.FromSeconds(45));
            Assert.Equal(TimeSpan.FromSeconds(15), s.Remaining);
            Assert.False(s.IsTimeUp);
            clock.Advance(TimeSpan.FromSeconds(20));
            Assert.True(s.IsTimeUp);
            Assert.Equal(TimeSpan.Zero, s.Remaining);
            Assert.Null(s.Answer(0));
        }

        [Fact]
        public void Pause_stops_the_clock()
        {
            var clock = new ManualClock(DateTime.UtcNow);
            var s = Make(QuizMode.Practice, 1, clock);
            clock.Advance(TimeSpan.FromSeconds(10));
            s.Pause();
            clock.Advance(TimeSpan.FromMinutes(5));
            Assert.Equal(10, s.Elapsed.TotalSeconds, 3);
            s.Resume();
            clock.Advance(TimeSpan.FromSeconds(5));
            Assert.Equal(15, s.Elapsed.TotalSeconds, 3);
        }

        [Fact]
        public void Navigator_states_flags_and_next_unanswered()
        {
            var s = Make(QuizMode.Exam, 4, new ManualClock(DateTime.UtcNow), TimeSpan.FromMinutes(5));
            s.Answer(0);
            s.ToggleFlag();
            Assert.True(s.Items[0].Flagged);
            Assert.True(s.Items[0].IsAnswered);
            Assert.Equal(1, s.NextUnanswered());
            s.GoTo(3);
            s.Answer(1);
            Assert.Equal(1, s.NextUnanswered()); // wraps around
            Assert.Equal(2, s.AnsweredCount);
            Assert.Equal(1, s.FlaggedCount);
            s.ToggleFlag();
            Assert.Equal(2, s.FlaggedCount);
        }

        [Fact]
        public void Result_counts_and_pass_threshold()
        {
            var s = Make(QuizMode.Exam, 10, new ManualClock(DateTime.UtcNow), TimeSpan.FromMinutes(5));
            for (int i = 0; i < 9; i++)
            {
                s.GoTo(i);
                s.Answer(s.Current!.Order.CorrectDisplay);
            }
            s.Finish();
            var r = s.GetResult(90);
            Assert.Equal(9, r.Correct);
            Assert.Equal(1, r.Unanswered);
            Assert.Equal(0, r.Wrong);
            Assert.Equal(90, r.Percent, 6);
            Assert.True(r.Passed);
            Assert.Equal(new[] { 9 }, r.MistakeIndexes);
            Assert.False(s.GetResult(91).Passed);
        }

        [Fact]
        public void Snapshot_round_trip_keeps_answers_flags_order_and_time()
        {
            var clock = new ManualClock(new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc));
            var qs = Enumerable.Range(0, 5).Select(i => TestData.Q("q" + i, correct: 1)).ToArray();
            var bank = TestData.Bank(qs);
            var s = new QuizSession(QuizMode.Exam, qs.Select(q => (q, Shuffler.Shuffle(q, new Random(9)))).ToList(), clock, TimeSpan.FromMinutes(40));
            s.Answer(3);
            s.GoTo(2);
            s.ToggleFlag();
            clock.Advance(TimeSpan.FromMinutes(7));

            var json = JsonSerializer.Serialize(s.ToSnapshot(), Json.Options);
            clock.Advance(TimeSpan.FromHours(3)); // app was closed meanwhile: that time does not count
            var r = QuizSession.FromSnapshot(JsonSerializer.Deserialize<SessionSnapshot>(json, Json.Options)!, bank, Shuffler, clock)!;

            Assert.Equal(2, r.CurrentIndex);
            Assert.Equal(s.Items[0].SelectedOriginal, r.Items[0].SelectedOriginal);
            Assert.True(r.Items[2].Flagged);
            Assert.Equal(s.Items[0].Order.Order, r.Items[0].Order.Order);
            Assert.Equal(TimeSpan.FromMinutes(33), r.Remaining);
        }

        [Fact]
        public void Snapshot_drops_questions_missing_from_new_base()
        {
            var clock = new ManualClock(DateTime.UtcNow);
            var qs = Enumerable.Range(0, 3).Select(i => TestData.Q("q" + i)).ToArray();
            var s = new QuizSession(QuizMode.Exam, qs.Select(q => (q, Shuffler.Identity(q))).ToList(), clock, TimeSpan.FromMinutes(1));
            var snap = s.ToSnapshot();
            var r = QuizSession.FromSnapshot(snap, TestData.Bank(qs[0], qs[2]), Shuffler, clock)!;
            Assert.Equal(2, r.Items.Count);
            Assert.Null(QuizSession.FromSnapshot(snap, TestData.Bank(TestData.Q("other")), Shuffler, clock));
        }
    }
}
