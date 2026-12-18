using System;
using System.Collections.Generic;
using System.Linq;

namespace PddTest.Core.Sessions
{
    public sealed class TopicScore
    {
        public TopicScore(string topic, int total, int correct)
        {
            Topic = topic;
            Total = total;
            Correct = correct;
        }

        public string Topic { get; }
        public int Total { get; }
        public int Correct { get; }
        public double Percent => Total == 0 ? 0 : 100.0 * Correct / Total;
    }

    public sealed class QuizResult
    {
        public int Total { get; private set; }
        public int Correct { get; private set; }
        public int Wrong { get; private set; }
        public int Unanswered { get; private set; }
        public double Percent { get; private set; }
        public double PassPercent { get; private set; }
        public bool Passed { get; private set; }
        public TimeSpan Duration { get; private set; }
        public IReadOnlyList<TopicScore> ByTopic { get; private set; } = Array.Empty<TopicScore>();

        /// <summary>Indexes (in the session) of wrong or unanswered questions, for review.</summary>
        public IReadOnlyList<int> MistakeIndexes { get; private set; } = Array.Empty<int>();

        public static QuizResult From(QuizSession s, double passPercent)
        {
            int total = s.Items.Count;
            int correct = s.Items.Count(i => i.IsCorrect == true);
            int unanswered = s.Items.Count(i => !i.IsAnswered);
            double percent = total == 0 ? 0 : 100.0 * correct / total;
            return new QuizResult
            {
                Total = total,
                Correct = correct,
                Unanswered = unanswered,
                Wrong = total - correct - unanswered,
                Percent = percent,
                PassPercent = passPercent,
                // Compare with a tiny tolerance so 36/40 = 90% passes a 90% threshold.
                Passed = total > 0 && percent + 1e-9 >= passPercent,
                Duration = s.Elapsed,
                ByTopic = s.Items
                    .GroupBy(i => i.Question.Topic)
                    .Select(g => new TopicScore(g.Key, g.Count(), g.Count(i => i.IsCorrect == true)))
                    .OrderBy(t => t.Percent)
                    .ThenBy(t => t.Topic, StringComparer.Ordinal)
                    .ToList(),
                MistakeIndexes = s.Items
                    .Select((item, idx) => (item, idx))
                    .Where(x => x.item.IsCorrect != true)
                    .Select(x => x.idx)
                    .ToList(),
            };
        }
    }
}
