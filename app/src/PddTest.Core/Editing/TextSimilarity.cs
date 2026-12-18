using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace PddTest.Core.Editing
{
    /// <summary>
    /// The near-duplicate measure of scripts/similarity.py: difflib.SequenceMatcher(autojunk=False).ratio()
    /// over the normalized text "question + correct answer". Same numbers as the Python script.
    /// </summary>
    public static class TextSimilarity
    {
        public const double DefaultThreshold = 0.85;

        private static readonly Regex NonWord = new Regex(@"[^\w\s]", RegexOptions.CultureInvariant);
        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.CultureInvariant);

        /// <summary>common.normalize: lower case, ё → е, punctuation → space, single spaces.</summary>
        public static string Normalize(string text)
        {
            var t = (text ?? "").ToLowerInvariant().Replace('ё', 'е');
            t = NonWord.Replace(t, " ");
            return Spaces.Replace(t, " ").Trim();
        }

        public static string KeyText(string question, IReadOnlyList<string> options, int correct)
        {
            var answer = correct >= 0 && correct < options.Count ? options[correct] : "";
            return Normalize(question + " " + answer);
        }

        /// <summary>SequenceMatcher(None, a, b, autojunk=False).ratio().</summary>
        public static double Ratio(string a, string b)
        {
            int total = a.Length + b.Length;
            if (total == 0) return 1.0;
            return 2.0 * Matches(a, b) / total;
        }

        /// <summary>
        /// Ratio as similar_pairs computes it (the longer text as the first sequence), or 0 when the cheap upper
        /// bounds already show it is below <paramref name="threshold"/>.
        /// </summary>
        public static double PairRatio(string x, string y, double threshold)
        {
            if (x.Length == 0 || y.Length == 0) return 0;
            string a = x.Length >= y.Length ? x : y; // seq1 = longer (sorted by length in similarity.py)
            string b = ReferenceEquals(a, x) ? y : x;
            if (2.0 * b.Length / (a.Length + b.Length) < threshold) return 0;
            if (QuickRatio(a, b) < threshold) return 0;
            return Ratio(a, b);
        }

        /// <summary>difflib quick_ratio: upper bound from common characters.</summary>
        public static double QuickRatio(string a, string b)
        {
            var counts = new Dictionary<char, int>();
            foreach (var c in b) counts[c] = counts.TryGetValue(c, out var n) ? n + 1 : 1;
            int matches = 0;
            foreach (var c in a)
            {
                if (counts.TryGetValue(c, out var n) && n > 0)
                {
                    counts[c] = n - 1;
                    matches++;
                }
            }
            int total = a.Length + b.Length;
            return total == 0 ? 1.0 : 2.0 * matches / total;
        }

        private static int Matches(string a, string b)
        {
            var b2j = new Dictionary<char, List<int>>();
            for (int j = 0; j < b.Length; j++)
            {
                if (!b2j.TryGetValue(b[j], out var list)) b2j[b[j]] = list = new List<int>();
                list.Add(j);
            }
            int sum = 0;
            var queue = new Stack<(int alo, int ahi, int blo, int bhi)>();
            queue.Push((0, a.Length, 0, b.Length));
            while (queue.Count > 0)
            {
                var (alo, ahi, blo, bhi) = queue.Pop();
                var (i, j, k) = FindLongestMatch(a, b2j, alo, ahi, blo, bhi);
                if (k == 0) continue;
                sum += k;
                if (alo < i && blo < j) queue.Push((alo, i, blo, j));
                if (i + k < ahi && j + k < bhi) queue.Push((i + k, ahi, j + k, bhi));
            }
            return sum;
        }

        private static (int, int, int) FindLongestMatch(string a, Dictionary<char, List<int>> b2j, int alo, int ahi, int blo, int bhi)
        {
            int besti = alo, bestj = blo, bestsize = 0;
            var j2len = new Dictionary<int, int>();
            for (int i = alo; i < ahi; i++)
            {
                var newj2len = new Dictionary<int, int>();
                if (b2j.TryGetValue(a[i], out var idx))
                {
                    foreach (var j in idx)
                    {
                        if (j < blo) continue;
                        if (j >= bhi) break;
                        int k = (j2len.TryGetValue(j - 1, out var prev) ? prev : 0) + 1;
                        newj2len[j] = k;
                        if (k > bestsize)
                        {
                            besti = i - k + 1;
                            bestj = j - k + 1;
                            bestsize = k;
                        }
                    }
                }
                j2len = newj2len;
            }
            return (besti, bestj, bestsize);
        }
    }
}
