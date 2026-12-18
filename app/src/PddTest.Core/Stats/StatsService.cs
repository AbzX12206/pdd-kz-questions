using System;
using System.Collections.Generic;
using System.Linq;
using PddTest.Core.Questions;
using PddTest.Core.Srs;
using PddTest.Core.Storage;

namespace PddTest.Core.Stats
{
    public sealed class TopicProgress
    {
        public string Topic { get; set; } = "";
        public int Questions { get; set; }

        /// <summary>Distinct questions answered at least once.</summary>
        public int Seen { get; set; }

        /// <summary>Questions whose last answer was right.</summary>
        public int Mastered { get; set; }

        public int Answers { get; set; }
        public int CorrectAnswers { get; set; }
        public double Accuracy => Answers == 0 ? 0 : 100.0 * CorrectAnswers / Answers;
        public double Coverage => Questions == 0 ? 0 : 100.0 * Seen / Questions;
    }

    public sealed class DayPoint
    {
        public DateTime Day { get; set; }
        public int Answers { get; set; }
        public int Correct { get; set; }
        public double Accuracy => Answers == 0 ? 0 : 100.0 * Correct / Answers;
    }

    public enum Readiness
    {
        NotEnoughData,
        NotReady,
        AlmostReady,
        Ready,
    }

    public sealed class StatsSummary
    {
        public int TotalAnswers { get; set; }
        public int CorrectAnswers { get; set; }
        public double Accuracy => TotalAnswers == 0 ? 0 : 100.0 * CorrectAnswers / TotalAnswers;
        public int QuestionsSeen { get; set; }
        public int QuestionsTotal { get; set; }
        public int ReviewDue { get; set; }
        public int[] BoxCounts { get; set; } = new int[Leitner.Boxes];
        public IReadOnlyList<TopicProgress> Topics { get; set; } = Array.Empty<TopicProgress>();
        public IReadOnlyList<TopicProgress> WeakTopics { get; set; } = Array.Empty<TopicProgress>();
        public IReadOnlyList<DayPoint> Days { get; set; } = Array.Empty<DayPoint>();
        public IReadOnlyList<AttemptRecord> Exams { get; set; } = Array.Empty<AttemptRecord>();
        public Readiness Readiness { get; set; }

        /// <summary>Average percent of the last exams used for readiness (null if none).</summary>
        public double? RecentExamAverage { get; set; }

        public int StreakDays { get; set; }
    }

    public static class StatsService
    {
        public const int ReadinessExamCount = 5;
        public const int WeakTopicMinAnswers = 5;

        public static StatsSummary Build(
            QuestionBank bank,
            IReadOnlyList<AnswerRecord> answers,
            IReadOnlyList<QuestionState> states,
            IReadOnlyList<AttemptRecord> exams,
            double passPercent,
            DateTime today,
            int days = 30)
        {
            // Only answers to questions that still exist count; the rest stay stored but hidden.
            var known = answers.Where(a => bank.Contains(a.QuestionId)).ToList();
            var lastByQuestion = known
                .GroupBy(a => a.QuestionId)
                .ToDictionary(g => g.Key, g => g.OrderBy(a => a.AnsweredAtUtc).Last().Correct);

            var topics = bank.Topics.Select(t =>
            {
                var qs = bank.ByTopic(t).Where(q => q.IsOk).Select(q => q.Id).ToList();
                var ids = new HashSet<string>(qs);
                var ta = known.Where(a => ids.Contains(a.QuestionId)).ToList();
                return new TopicProgress
                {
                    Topic = t,
                    Questions = qs.Count,
                    Seen = qs.Count(lastByQuestion.ContainsKey),
                    Mastered = qs.Count(id => lastByQuestion.TryGetValue(id, out var ok) && ok),
                    Answers = ta.Count,
                    CorrectAnswers = ta.Count(a => a.Correct),
                };
            }).ToList();

            var start = today.Date.AddDays(-(days - 1));
            var byDay = known
                .GroupBy(a => a.AnsweredAtUtc.ToLocalTime().Date)
                .ToDictionary(g => g.Key, g => (g.Count(), g.Count(a => a.Correct)));
            var series = Enumerable.Range(0, days)
                .Select(i => start.AddDays(i))
                .Select(d => byDay.TryGetValue(d, out var v)
                    ? new DayPoint { Day = d, Answers = v.Item1, Correct = v.Item2 }
                    : new DayPoint { Day = d })
                .ToList();

            int streak = 0;
            for (var d = today.Date; byDay.ContainsKey(d); d = d.AddDays(-1)) streak++;

            var knownStates = states.Where(s => bank.Contains(s.QuestionId)).ToList();
            var recent = exams.Where(e => e.Percent.HasValue).OrderByDescending(e => e.FinishedAtUtc).Take(ReadinessExamCount).ToList();
            double? avg = recent.Count == 0 ? (double?)null : recent.Average(e => e.Percent!.Value);

            return new StatsSummary
            {
                TotalAnswers = known.Count,
                CorrectAnswers = known.Count(a => a.Correct),
                QuestionsSeen = lastByQuestion.Count,
                QuestionsTotal = bank.OkQuestions.Count,
                ReviewDue = Leitner.Due(knownStates, today).Count,
                BoxCounts = Leitner.CountByBox(knownStates),
                Topics = topics,
                WeakTopics = topics
                    .Where(t => t.Answers >= WeakTopicMinAnswers)
                    .OrderBy(t => t.Accuracy)
                    .ThenBy(t => t.Topic, StringComparer.Ordinal)
                    .Take(3)
                    .ToList(),
                Days = series,
                Exams = exams,
                RecentExamAverage = avg,
                Readiness = EstimateReadiness(recent.Select(e => e.Percent!.Value).ToList(), passPercent),
                StreakDays = streak,
            };
        }

        /// <summary>
        /// Simple readiness estimate from the last exams (newest first): at least 3 exams needed; "ready" when
        /// the average and each of the last three pass; "almost" when the average is within 10 points of the threshold.
        /// </summary>
        public static Readiness EstimateReadiness(IReadOnlyList<double> recentPercents, double passPercent)
        {
            if (recentPercents.Count < 3) return Readiness.NotEnoughData;
            var avg = recentPercents.Average();
            if (avg >= passPercent && recentPercents.Take(3).All(p => p >= passPercent)) return Readiness.Ready;
            if (avg >= passPercent - 10) return Readiness.AlmostReady;
            return Readiness.NotReady;
        }
    }
}
