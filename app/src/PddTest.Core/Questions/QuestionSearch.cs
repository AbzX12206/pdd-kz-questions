using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PddTest.Core.Questions
{
    /// <summary>Search over question text, options, rule references and sign codes.</summary>
    public sealed class QuestionSearch
    {
        private readonly IReadOnlyList<Entry> _entries;

        private sealed class Entry
        {
            public Entry(Question q)
            {
                Question = q;
                Text = Fold(q.Text + "\n" + string.Join("\n", q.Options) + "\n" + q.Explanation);
                RuleRef = Fold(q.RuleRef);
                Signs = q.SignCodes.Select(Fold).ToArray();
            }

            public Question Question { get; }
            public string Text { get; }
            public string RuleRef { get; }
            public string[] Signs { get; }
        }

        public QuestionSearch(QuestionBank bank)
        {
            _entries = bank.Questions.Select(q => new Entry(q)).ToList();
        }

        /// <summary>
        /// All words of the query must match somewhere. Sign codes and rule refs that match exactly rank first.
        /// Empty query with a topic returns the whole topic.
        /// </summary>
        public IReadOnlyList<Question> Search(string? query, string? topic = null, int limit = 500)
        {
            var words = Fold(query ?? "").Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            var results = new List<(Question q, int score)>();
            foreach (var e in _entries)
            {
                if (!string.IsNullOrEmpty(topic) && e.Question.Topic != topic) continue;
                if (words.Length == 0)
                {
                    if (string.IsNullOrEmpty(topic)) continue;
                    results.Add((e.Question, 0));
                    continue;
                }

                int score = 0;
                bool all = true;
                foreach (var w in words)
                {
                    var wNoPrefix = StripRulePrefix(w);
                    if (e.Signs.Any(s => s == w)) score += 10;
                    else if (e.Signs.Any(s => s.StartsWith(w, StringComparison.Ordinal))) score += 5;
                    else if (wNoPrefix.Length > 0 && ContainsRuleNumber(e.RuleRef, wNoPrefix)) score += 8;
                    else if (e.RuleRef.Contains(w)) score += 4;
                    else if (e.Text.Contains(w)) score += 1;
                    else { all = false; break; }
                }
                if (all) results.Add((e.Question, score));
            }

            return results
                .OrderByDescending(r => r.score)
                .Take(limit)
                .Select(r => r.q)
                .ToList();
        }

        private static string StripRulePrefix(string w)
        {
            if (w.StartsWith("п.", StringComparison.Ordinal)) return w.Substring(2);
            if (w.StartsWith("п", StringComparison.Ordinal) && w.Length > 1 && char.IsDigit(w[1])) return w.Substring(1);
            return char.IsDigit(w.FirstOrDefault()) ? w : "";
        }

        /// <summary>True when "п. 73 2)" style refs contain the number as a whole token.</summary>
        private static bool ContainsRuleNumber(string ruleRef, string number)
        {
            int idx = 0;
            while ((idx = ruleRef.IndexOf(number, idx, StringComparison.Ordinal)) >= 0)
            {
                bool startOk = idx == 0 || !char.IsDigit(ruleRef[idx - 1]) && ruleRef[idx - 1] != '.';
                int end = idx + number.Length;
                bool endOk = end >= ruleRef.Length || !char.IsDigit(ruleRef[end]);
                if (startOk && endOk) return true;
                idx = end;
            }
            return false;
        }

        public static string Fold(string s) => (s ?? "").ToLower(CultureInfo.InvariantCulture).Replace('ё', 'е');
    }
}
