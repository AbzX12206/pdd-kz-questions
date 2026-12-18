using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PddTest.Core.Common;
using PddTest.Core.Options;
using PddTest.Core.Questions;
using PddTest.Core.Sessions;
using PddTest.Core.Stats;
using PddTest.Core.Storage;
using Xunit;

namespace PddTest.Core.Tests
{
    public class StudyServiceTests
    {
        private sealed class Env
        {
            public Env(QuestionBank bank, ProgressStore? store = null)
            {
                Bank = bank;
                Store = store ?? ProgressStore.OpenInMemory();
                Clock = new ManualClock(new DateTime(2026, 12, 17, 9, 0, 0, DateTimeKind.Utc));
                Service = new StudyService(() => Bank, Store, () => Settings, () => new OptionShuffler(DataConfig.DefaultPinnedMarkers),
                    () => new Dictionary<string, double>(), Clock, new Random(42));
            }

            public QuestionBank Bank { get; set; }
            public ProgressStore Store { get; }
            public ManualClock Clock { get; }
            public AppSettings Settings { get; } = new AppSettings();
            public StudyService Service { get; }
        }

        [Fact]
        public void Only_ok_questions_go_into_exam_and_practice()
        {
            var bank = TestData.Bank(TestData.Q("a"), TestData.Q("b", status: "needs_review"), TestData.Q("c"));
            var e = new Env(bank);
            Assert.DoesNotContain(e.Service.CreateExam(new HashSet<string>()).Items, i => i.Question.Id == "b");
            Assert.DoesNotContain(e.Service.CreatePractice(Array.Empty<string>(), Array.Empty<int>()).Items, i => i.Question.Id == "b");
            Assert.DoesNotContain(e.Service.CreateMarathon(true).Items, i => i.Question.Id == "b");
        }

        [Fact]
        public void Exam_excludes_image_questions_without_media_unless_enabled()
        {
            var bank = TestData.Bank(TestData.Q("plain"), TestData.Q("img", needsImage: true), TestData.Q("img2", needsImage: true));
            var e = new Env(bank);
            var media = new HashSet<string> { "img2" };
            Assert.Equal(new[] { "img2", "plain" }, e.Service.ExamPool(media).Select(q => q.Id).OrderBy(x => x));
            e.Settings.ExamIncludeWithoutImage = true;
            Assert.Equal(3, e.Service.ExamPool(media).Count);
        }

        [Fact]
        public void Wrong_practice_answer_appears_in_errors_and_moves_up_when_right()
        {
            var bank = TestData.Bank(TestData.Q("a", correct: 1), TestData.Q("b", correct: 2));
            var e = new Env(bank);
            var s = e.Service.CreatePractice(Array.Empty<string>(), Array.Empty<int>(), shuffleQuestions: false);
            var item = s.Current!;
            var o = s.Answer((item.Order.CorrectDisplay + 1) % item.Order.Order.Count)!;
            e.Service.OnAnswered(s, o);

            Assert.Equal(1, e.Service.CountDueErrors());
            var errors = e.Service.CreateErrors();
            Assert.Equal("a", errors.Current!.Question.Id);
            var ok = errors.Answer(errors.Current.Order.CorrectDisplay)!;
            e.Service.OnAnswered(errors, ok);
            Assert.Equal(2, e.Store.GetState("a")!.Box);
            Assert.Equal(0, e.Service.CountDueErrors());
            Assert.Equal(2, e.Store.GetAnswers().Count);
        }

        [Fact]
        public void Exam_is_restored_after_crash_and_finishing_records_answers()
        {
            var bank = TestData.Bank(Enumerable.Range(0, 10).Select(i => TestData.Q("q" + i, topic: "t" + (i % 3))).ToArray());
            var e = new Env(bank);
            e.Settings.ExamQuestionCount = 5;
            var exam = e.Service.CreateExam(new HashSet<string>());
            Assert.Equal(5, exam.Items.Count);
            e.Service.OnAnswered(exam, exam.Answer(exam.Current!.Order.CorrectDisplay)!);
            exam.ToggleFlag();
            e.Service.SaveExamState(exam);
            e.Clock.Advance(TimeSpan.FromMinutes(3));
            Assert.Empty(e.Store.GetAnswers()); // exam answers count at the end

            // "Crash": a new service over the same store.
            var e2 = new Env(bank, e.Store);
            Assert.True(e2.Service.HasActiveExam());
            var restored = e2.Service.RestoreActiveExam()!;
            Assert.Equal(exam.Items.Select(i => i.Question.Id), restored.Items.Select(i => i.Question.Id));
            Assert.True(restored.Items[0].IsAnswered);
            Assert.True(restored.Items[0].Flagged);

            var result = e2.Service.FinishExam(restored);
            Assert.Equal(5, result.Total);
            Assert.Equal(1, result.Correct);
            Assert.False(result.Passed);
            Assert.False(e2.Service.HasActiveExam());
            Assert.Single(e2.Store.GetAnswers());
            Assert.Single(e2.Store.GetFinishedAttempts("exam"));
        }

        [Fact]
        public void Marathon_keeps_place_and_survives_base_update()
        {
            var qs = Enumerable.Range(0, 6).Select(i => TestData.Q("q" + i)).ToArray();
            var e = new Env(TestData.Bank(qs));
            var m = e.Service.CreateMarathon(false);
            m.GoTo(3);
            var currentId = m.Current!.Question.Id;
            e.Service.SaveMarathonPosition(m);

            var again = e.Service.CreateMarathon(false);
            Assert.Equal(currentId, again.Current!.Question.Id);
            Assert.Equal(m.Items.Select(i => i.Question.Id), again.Items.Select(i => i.Question.Id));

            // Update removes one earlier question and adds a new one.
            var removed = m.Items[0].Question.Id;
            e.Bank = TestData.Bank(qs.Where(q => q.Id != removed).Concat(new[] { TestData.Q("new") }).ToArray());
            var updated = e.Service.CreateMarathon(false);
            Assert.Equal(currentId, updated.Current!.Question.Id);
            Assert.Equal("new", updated.Items.Last().Question.Id);
            Assert.DoesNotContain(updated.Items, i => i.Question.Id == removed);

            Assert.Equal(0, e.Service.CreateMarathon(true).CurrentIndex);
        }

        [Fact]
        public void Progress_is_kept_for_ids_missing_after_update_and_returns_with_them()
        {
            var a = TestData.Q("a");
            var b = TestData.Q("b");
            var e = new Env(TestData.Bank(a, b));
            e.Store.SetFavorite("b", true);
            var s = e.Service.CreateFromQuestions(QuizMode.Search, new[] { b });
            e.Service.OnAnswered(s, s.Answer((s.Current!.Order.CorrectDisplay + 1) % 4)!);

            e.Bank = TestData.Bank(a); // "b" disappeared
            Assert.Empty(e.Service.CreateFavorites().Items);
            Assert.Equal(0, e.Service.CountDueErrors());
            var stats = StatsService.Build(e.Bank, e.Store.GetAnswers(), e.Store.GetAllStates(), e.Store.GetFinishedAttempts("exam"), 90, e.Clock.Today);
            Assert.Equal(0, stats.TotalAnswers);

            e.Bank = TestData.Bank(a, b); // and came back
            Assert.Single(e.Service.CreateFavorites().Items);
            Assert.Equal(1, e.Service.CountDueErrors());
        }

        [Fact]
        public void Database_update_preview_and_apply()
        {
            var dir = TestData.TempDir();
            var bundled = Path.Combine(dir, "bundled.json");
            File.Copy(TestData.QuestionsPath, bundled);
            var user = Path.Combine(dir, "user", "questions.json");
            var src = new QuestionSource(bundled, user, NullLog.Instance);
            var first = src.Load();
            Assert.Equal(QuestionOrigin.Bundled, src.Origin);

            var candidate = Path.Combine(dir, "new.json");
            File.WriteAllText(candidate, @"{""pdd_edition"":""2027-01-01"",""questions"":[
                {""id"":""obshchie-001"",""question"":""Q?"",""options"":[""a"",""b"",""c""],""correct"":0},
                {""id"":""new-1"",""question"":""Q2?"",""options"":[""a"",""b"",""c""],""correct"":5}]}");
            var preview = src.Preview(candidate);
            Assert.True(preview.CanApply);
            Assert.Equal(1, preview.Result.AcceptedCount);
            Assert.Single(preview.Result.Rejected);
            Assert.Equal(first.Bank.Count - 1, preview.RemovedIds);

            var applied = src.Apply(preview);
            Assert.Equal(QuestionOrigin.UserUpdate, src.Origin);
            Assert.Equal("2027-01-01", applied.Bank.PddEdition);
            Assert.Equal(QuestionOrigin.UserUpdate, new QuestionSource(bundled, user, NullLog.Instance).Let(s => { s.Load(); return s.Origin; }));

            src.ResetToBundled();
            Assert.Equal(QuestionOrigin.Bundled, src.Origin);

            File.WriteAllText(candidate, "garbage");
            Assert.False(src.Preview(candidate).CanApply);
        }

        [Fact]
        public void Stats_summary_topics_days_and_readiness()
        {
            var bank = TestData.Bank(TestData.Q("a", topic: "x"), TestData.Q("b", topic: "x"), TestData.Q("c", topic: "y"));
            var now = new DateTime(2026, 12, 17, 9, 0, 0, DateTimeKind.Utc);
            var answers = new List<AnswerRecord>
            {
                new AnswerRecord { QuestionId = "a", Correct = true, AnsweredAtUtc = now },
                new AnswerRecord { QuestionId = "a", Correct = false, AnsweredAtUtc = now.AddMinutes(1) },
                new AnswerRecord { QuestionId = "c", Correct = true, AnsweredAtUtc = now.AddDays(-1) },
                new AnswerRecord { QuestionId = "gone", Correct = true, AnsweredAtUtc = now },
            };
            var today = now.ToLocalTime().Date;
            var s = StatsService.Build(bank, answers, Array.Empty<Srs.QuestionState>(), Array.Empty<AttemptRecord>(), 90, today);
            Assert.Equal(3, s.TotalAnswers);
            Assert.Equal(2, s.QuestionsSeen);
            var x = s.Topics.Single(t => t.Topic == "x");
            Assert.Equal(1, x.Seen);
            Assert.Equal(0, x.Mastered); // last answer was wrong
            Assert.Equal(30, s.Days.Count);
            Assert.Equal(2, s.Days.Last().Answers);
            Assert.Equal(2, s.StreakDays);
            Assert.Equal(Readiness.NotEnoughData, s.Readiness);

            Assert.Equal(Readiness.Ready, StatsService.EstimateReadiness(new double[] { 95, 92, 90, 90 }, 90));
            Assert.Equal(Readiness.AlmostReady, StatsService.EstimateReadiness(new double[] { 85, 88, 90 }, 90));
            Assert.Equal(Readiness.NotReady, StatsService.EstimateReadiness(new double[] { 50, 60, 70 }, 90));
        }
    }

    internal static class LetExt
    {
        public static TR Let<T, TR>(this T value, Func<T, TR> f) => f(value);
    }
}
