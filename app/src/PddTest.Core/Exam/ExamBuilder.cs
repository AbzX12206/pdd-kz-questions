using System;
using System.Collections.Generic;
using System.Linq;
using PddTest.Core.Questions;

namespace PddTest.Core.Exam
{
    /// <summary>
    /// Picks exam questions at random with per-topic proportions. Weights come from config.json "topics";
    /// topics without a weight get one proportional to their size. No question repeats.
    /// </summary>
    public static class ExamBuilder
    {
        public static IReadOnlyList<Question> Build(
            IReadOnlyList<Question> pool,
            int count,
            IReadOnlyDictionary<string, double>? topicWeights,
            Random rng)
        {
            if (count <= 0 || pool.Count == 0) return Array.Empty<Question>();

            var byTopic = pool
                .GroupBy(q => q.Topic, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
            if (count >= pool.Count)
                return ShuffleCopy(pool, rng);

            var quotas = Allocate(byTopic.ToDictionary(kv => kv.Key, kv => kv.Value.Count), count, topicWeights);

            var picked = new List<Question>(count);
            foreach (var kv in quotas)
            {
                if (kv.Value <= 0) continue;
                var list = ShuffleCopy(byTopic[kv.Key], rng);
                picked.AddRange(list.Take(kv.Value));
            }
            return ShuffleCopy(picked, rng);
        }

        /// <summary>
        /// Largest-remainder allocation of <paramref name="count"/> across topics, capped by available questions,
        /// with any shortfall redistributed to topics that still have questions.
        /// </summary>
        public static IReadOnlyDictionary<string, int> Allocate(
            IReadOnlyDictionary<string, int> available,
            int count,
            IReadOnlyDictionary<string, double>? topicWeights)
        {
            var result = available.Keys.ToDictionary(k => k, _ => 0, StringComparer.Ordinal);
            int total = available.Values.Sum();
            count = Math.Min(count, total);
            if (count == 0) return result;

            var weights = new Dictionary<string, double>(StringComparer.Ordinal);
            bool haveConfig = topicWeights != null && topicWeights.Count > 0;
            double meanConfigured = haveConfig ? topicWeights!.Values.Average() : 0;
            foreach (var kv in available)
            {
                if (kv.Value == 0) continue;
                double w;
                if (haveConfig && topicWeights!.TryGetValue(kv.Key, out var cw)) w = cw;
                else if (haveConfig) w = Math.Min(meanConfigured, kv.Value); // unknown topic: average weight, never more than its size
                else w = kv.Value; // no config: proportional to topic size
                if (w > 0) weights[kv.Key] = w;
            }

            int remaining = count;
            // Repeat: allocate by weight among topics with spare capacity until all seats are filled.
            while (remaining > 0)
            {
                var open = weights.Keys.Where(k => result[k] < available[k]).ToList();
                if (open.Count == 0) break;
                double sumW = open.Sum(k => weights[k]);
                var shares = open
                    .Select(k => (k, exact: remaining * weights[k] / sumW))
                    .ToList();

                int assigned = 0;
                var remainders = new List<(string k, double rem)>();
                foreach (var (k, exact) in shares)
                {
                    int spare = available[k] - result[k];
                    int whole = Math.Min((int)Math.Floor(exact), spare);
                    result[k] += whole;
                    assigned += whole;
                    if (result[k] < available[k]) remainders.Add((k, exact - Math.Floor(exact)));
                }

                int left = remaining - assigned;
                foreach (var (k, _) in remainders.OrderByDescending(r => r.rem).ThenBy(r => r.k, StringComparer.Ordinal))
                {
                    if (left == 0) break;
                    if (result[k] >= available[k]) continue;
                    result[k]++;
                    left--;
                }

                if (left == remaining) break; // no progress possible
                remaining = left;
            }
            return result;
        }

        private static List<T> ShuffleCopy<T>(IReadOnlyList<T> source, Random rng)
        {
            var list = source.ToList();
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }
    }
}
