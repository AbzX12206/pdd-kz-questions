using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PddTest.Core.Questions;

namespace PddTest.Core.Options
{
    /// <summary>
    /// Display order of a question's options. <see cref="Order"/>[displayIndex] = original index in the data.
    /// The mapping is stored explicitly so the correct answer always comes from the original data.
    /// </summary>
    public sealed class OptionOrder
    {
        public OptionOrder(IReadOnlyList<int> order, int correctOriginal)
        {
            Order = order;
            CorrectOriginal = correctOriginal;
            CorrectDisplay = -1;
            for (int i = 0; i < order.Count; i++)
                if (order[i] == correctOriginal) CorrectDisplay = i;
            if (CorrectDisplay < 0) throw new ArgumentException("Order does not contain the correct option.");
        }

        public IReadOnlyList<int> Order { get; }
        public int CorrectOriginal { get; }
        public int CorrectDisplay { get; }

        public int ToOriginal(int displayIndex) => Order[displayIndex];

        public int ToDisplay(int originalIndex)
        {
            for (int i = 0; i < Order.Count; i++)
                if (Order[i] == originalIndex) return i;
            return -1;
        }
    }

    /// <summary>
    /// Shuffles options. Options that start with a pinned marker ("барлығы дұрыс", "ешқайсысы дұрыс емес" and so on)
    /// always stay last, in their original relative order.
    /// </summary>
    public sealed class OptionShuffler
    {
        private readonly IReadOnlyList<string> _markers;

        public OptionShuffler(IEnumerable<string> markers)
        {
            _markers = markers.Select(Normalize).Where(m => m.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        }

        public IReadOnlyList<string> Markers => _markers;

        public bool IsPinned(string option)
        {
            var n = Normalize(option);
            foreach (var m in _markers)
                if (n.StartsWith(m, StringComparison.Ordinal)) return true;
            return false;
        }

        public OptionOrder Identity(Question q)
            => new OptionOrder(Enumerable.Range(0, q.Options.Count).ToArray(), q.Correct);

        public OptionOrder Shuffle(Question q, Random rng, bool shuffle = true)
        {
            // Options that name pictures in order («1-сурет», «2-сурет», «екеуінде де») keep their order.
            if (!shuffle || !q.ShuffleOptions) return Identity(q);
            var free = new List<int>();
            var pinned = new List<int>();
            for (int i = 0; i < q.Options.Count; i++)
                (IsPinned(q.Options[i]) ? pinned : free).Add(i);

            for (int i = free.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (free[i], free[j]) = (free[j], free[i]);
            }
            free.AddRange(pinned);
            return new OptionOrder(free, q.Correct);
        }

        /// <summary>Restores a stored order; falls back to identity if it no longer fits the question.</summary>
        public OptionOrder Restore(Question q, IReadOnlyList<int>? stored)
        {
            if (!q.ShuffleOptions) return Identity(q);
            if (stored == null || stored.Count != q.Options.Count) return Identity(q);
            var set = new HashSet<int>(stored);
            if (set.Count != q.Options.Count || set.Any(i => i < 0 || i >= q.Options.Count)) return Identity(q);
            return new OptionOrder(stored.ToArray(), q.Correct);
        }

        /// <summary>Lower case, quotes and leading punctuation removed, spaces collapsed.</summary>
        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            bool space = false;
            foreach (var ch in s.Trim().ToLower(CultureInfo.InvariantCulture))
            {
                if (ch == '«' || ch == '»' || ch == '"' || ch == '\'' || ch == '“' || ch == '”' || ch == '„') continue;
                if (char.IsWhiteSpace(ch))
                {
                    space = sb.Length > 0;
                    continue;
                }
                if (space) sb.Append(' ');
                space = false;
                sb.Append(ch);
            }
            // Strip leading punctuation like "- " or "(".
            int start = 0;
            while (start < sb.Length && (char.IsPunctuation(sb[start]) || sb[start] == ' ')) start++;
            return sb.ToString(start, sb.Length - start).TrimEnd('.', '!', ' ');
        }
    }
}
