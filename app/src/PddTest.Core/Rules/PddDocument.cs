using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PddTest.Core.Editing;
using PddTest.Core.Signs;

namespace PddTest.Core.Rules
{
    public enum PddBlockKind
    {
        Part,     // "# "  — the Rules, an appendix
        Chapter,  // "## " — тарау, сурет
        Heading,  // "### "
        Note,     // "> "  — amendment notes and the source note
        Paragraph,
    }

    /// <summary>One paragraph (or heading) of the text, as shown in «ПДД мәтіні».</summary>
    public sealed class PddBlock
    {
        public PddBlock(int index, int line, PddBlockKind kind, string text)
        {
            Index = index;
            Line = line;
            Kind = kind;
            Text = text;
        }

        public int Index { get; }

        /// <summary>Line in data/sources/pdd_text_kk.md (0-based).</summary>
        public int Line { get; }

        public PddBlockKind Kind { get; }
        public string Text { get; }

        /// <summary>rule_ref keys that start at this block ("п. 12", "п. 12 3)", "1-қосымша, 3.24").</summary>
        public List<string> Anchors { get; } = new List<string>();

        /// <summary>Index of the chapter (or part) heading this block belongs to.</summary>
        public int ChapterIndex { get; internal set; }

        public bool IsHeading => Kind == PddBlockKind.Part || Kind == PddBlockKind.Chapter || Kind == PddBlockKind.Heading;
    }

    public sealed class PddTocEntry
    {
        public PddTocEntry(string title, int blockIndex, int level)
        {
            Title = title;
            BlockIndex = blockIndex;
            Level = level;
        }

        public string Title { get; }
        public int BlockIndex { get; }

        /// <summary>0 = part (the Rules, an appendix), 1 = chapter.</summary>
        public int Level { get; }
    }

    public readonly struct PddSearchHit
    {
        public PddSearchHit(int block, int start, int length)
        {
            Block = block;
            Start = start;
            Length = length;
        }

        public int Block { get; }
        public int Start { get; }
        public int Length { get; }
    }

    public enum RefMatch
    {
        /// <summary>The rule_ref (or one of its parts) is a point of the text.</summary>
        Exact,

        /// <summary>The subpoint was not found; the reader opens the point it belongs to.</summary>
        Parent,

        NotFound,
    }

    public sealed class RefResolution
    {
        public RefResolution(RefMatch match, int block, string? key, IReadOnlyList<string> missing)
        {
            Match = match;
            Block = block;
            Key = key;
            Missing = missing;
        }

        public RefMatch Match { get; }

        /// <summary>Block to open; -1 when nothing was found.</summary>
        public int Block { get; }

        /// <summary>The key that was opened.</summary>
        public string? Key { get; }

        /// <summary>Parts of the rule_ref that are not in the text.</summary>
        public IReadOnlyList<string> Missing { get; }

        public bool Found => Block >= 0;
    }

    /// <summary>
    /// The official Kazakh text of the Rules (data/sources/pdd_text_kk.md) split into paragraphs for reading:
    /// contents, anchors for every rule_ref (the index of <see cref="PddText"/>), search, go to a point by number.
    /// </summary>
    public sealed class PddDocument
    {
        private const string Code = @"\d{1,2}\.\d{1,2}(?:\.\d{1,2})?";
        private static readonly Regex CodeRe = new Regex(Code, RegexOptions.CultureInvariant);
        private static readonly Regex CodeListBeforeWord = new Regex(
            "(" + Code + @"(?:\s*(?:,|-|–|және|немесе)\s*" + Code + @")*)\s*(?:-|–)?\s*(?:жол\s+)?(белгі|таңба)",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex Bold = new Regex(@"\*\*(.+?)\*\*", RegexOptions.CultureInvariant);

        private readonly Dictionary<string, int> _anchors = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<PddBlock> _blocks = new List<PddBlock>();
        private readonly List<PddTocEntry> _toc = new List<PddTocEntry>();
        private string[] _lower = Array.Empty<string>();

        private PddDocument(PddText index)
        {
            Index = index;
            Build();
        }

        public static PddDocument Empty { get; } = new PddDocument(PddText.Empty);

        public static PddDocument From(PddText text) => new PddDocument(text);

        public static PddDocument Parse(string markdown) => new PddDocument(PddText.Parse(markdown));

        public PddText Index { get; }
        public IReadOnlyList<PddBlock> Blocks => _blocks;
        public IReadOnlyList<PddTocEntry> Toc => _toc;
        public IReadOnlyDictionary<string, int> Anchors => _anchors;

        // ---------- structure ----------

        private void Build()
        {
            var lines = Index.Lines;
            int chapter = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                var raw = lines[i].TrimEnd();
                if (raw.Trim().Length == 0) continue;
                PddBlockKind kind;
                string text;
                if (raw.StartsWith("### ", StringComparison.Ordinal)) { kind = PddBlockKind.Heading; text = raw.Substring(4); }
                else if (raw.StartsWith("## ", StringComparison.Ordinal)) { kind = PddBlockKind.Chapter; text = raw.Substring(3); }
                else if (raw.StartsWith("# ", StringComparison.Ordinal)) { kind = PddBlockKind.Part; text = raw.Substring(2); }
                else if (raw.StartsWith(">", StringComparison.Ordinal)) { kind = PddBlockKind.Note; text = raw.TrimStart('>', ' '); }
                else if (raw.StartsWith("|", StringComparison.Ordinal))
                {
                    if (Regex.IsMatch(raw, @"^\|[\s\-:|]+$")) continue; // table rule
                    var cells = raw.Trim('|').Split('|').Select(c => c.Replace("[сурет]", "").Trim()).Where(c => c.Length > 0).ToList();
                    if (cells.Count == 0) continue;
                    kind = PddBlockKind.Paragraph;
                    text = string.Join(" — ", cells);
                }
                else { kind = PddBlockKind.Paragraph; text = raw.Replace("[сурет]", "").Trim(); }
                text = Bold.Replace(text, "$1").Trim();
                if (text.Length == 0) continue;
                var b = new PddBlock(_blocks.Count, i, kind, text);
                if (kind == PddBlockKind.Part || kind == PddBlockKind.Chapter)
                {
                    chapter = b.Index;
                    _toc.Add(new PddTocEntry(text, b.Index, kind == PddBlockKind.Part ? 0 : 1));
                }
                b.ChapterIndex = chapter;
                _blocks.Add(b);
            }
            _lower = _blocks.Select(x => Fold(x.Text)).ToArray();

            // Anchors: the first block at or after the line where a reference starts.
            var lineToBlock = new int[lines.Count + 1];
            int next = _blocks.Count;
            for (int l = lines.Count; l >= 0; l--)
            {
                while (next > 0 && _blocks[next - 1].Line >= l) next--;
                lineToBlock[l] = next < _blocks.Count ? next : _blocks.Count - 1;
            }
            foreach (var p in Index.Starts.OrderBy(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal))
            {
                if (_blocks.Count == 0 || p.Value < 0 || p.Value > lines.Count) continue;
                int bi = lineToBlock[p.Value];
                _anchors[p.Key] = bi;
                _blocks[bi].Anchors.Add(p.Key);
            }
        }

        /// <summary>Lower case without ё, for search (the same as the app's other searches).</summary>
        public static string Fold(string s) => (s ?? "").ToLowerInvariant().Replace('ё', 'е');

        /// <summary>The nearest anchor at or above the block (the point the block belongs to); null before the first point.</summary>
        public string? PointOf(int block)
        {
            for (int i = Math.Min(block, _blocks.Count - 1); i >= 0; i--)
            {
                var b = _blocks[i];
                if (b.Anchors.Count > 0) return b.Anchors.FirstOrDefault(a => !IsSubpoint(a)) ?? b.Anchors[0];
                if (b.IsHeading && i < block) return null;
            }
            return null;
        }

        private static bool IsSubpoint(string key) => key.EndsWith(")", StringComparison.Ordinal);

        /// <summary>Contents entry of the block's chapter.</summary>
        public PddTocEntry? ChapterOf(int block)
        {
            if (block < 0 || block >= _blocks.Count) return null;
            int ci = _blocks[block].ChapterIndex;
            return _toc.LastOrDefault(t => t.BlockIndex <= ci);
        }

        // ---------- search ----------

        /// <summary>All occurrences of the query (case and ё ignored), in reading order.</summary>
        public IReadOnlyList<PddSearchHit> Search(string? query, int limit = 2000)
        {
            var q = Fold((query ?? "").Trim());
            var hits = new List<PddSearchHit>();
            if (q.Length < 2) return hits;
            for (int b = 0; b < _lower.Length && hits.Count < limit; b++)
            {
                int from = 0;
                while (from <= _lower[b].Length - q.Length && hits.Count < limit)
                {
                    int i = _lower[b].IndexOf(q, from, StringComparison.Ordinal);
                    if (i < 0) break;
                    hits.Add(new PddSearchHit(b, i, q.Length));
                    from = i + q.Length;
                }
            }
            return hits;
        }

        // ---------- go to a point ----------

        private static readonly Regex PointNo = new Regex(@"^(?:п\.?\s*)?(\d{1,3})(?:-тармақ)?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex SubNo = new Regex(@"^(?:п\.?\s*)?(\d{1,3})(?:-тармақ)?[\s,.]*(?:\(?(\d{1,2})\)|(\d{1,2})\)?)(?:\s*тармақша)?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex SignNo = new Regex("^(" + Code + ")$", RegexOptions.CultureInvariant);

        /// <summary>
        /// The rule_ref key for what the user typed: "12" → п. 12, "12 3)" / "12.3)" / "12(3)" → п. 12 3),
        /// "3.24" → the sign (or marking) 3.24, or a rule_ref as written in the base. Null when it is not in the text.
        /// </summary>
        public string? KeyFor(string? input)
        {
            var s = Regex.Replace((input ?? "").Trim(), @"\s+", " ");
            if (s.Length == 0) return null;
            if (_anchors.ContainsKey(s)) return s;
            var m = PointNo.Match(s);
            if (m.Success) return Has("п. " + m.Groups[1].Value);
            m = SignNo.Match(s);
            if (m.Success) return Has("1-қосымша, " + s) ?? Has("2-қосымша, " + s);
            m = SubNo.Match(s);
            if (m.Success)
            {
                var sub = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                return Has("п. " + m.Groups[1].Value + " " + sub + ")");
            }
            return null;
        }

        private string? Has(string key) => _anchors.ContainsKey(key) ? key : null;

        /// <summary>Block of what the user typed, or -1.</summary>
        public int GoTo(string? input)
        {
            var k = KeyFor(input);
            return k != null && _anchors.TryGetValue(k, out var b) ? b : -1;
        }

        /// <summary>
        /// Where a question's rule_ref leads: the first part found in the text; a subpoint that is not in the text
        /// opens its point.
        /// </summary>
        public RefResolution Resolve(string? ruleRef)
        {
            var parts = PddText.SplitRefs(ruleRef);
            var missing = parts.Where(p => !_anchors.ContainsKey(p)).ToList();
            foreach (var p in parts)
                if (_anchors.TryGetValue(p, out var b)) return new RefResolution(RefMatch.Exact, b, p, missing);
            foreach (var p in parts)
            {
                var parent = ParentOf(p);
                if (parent != null && _anchors.TryGetValue(parent, out var b)) return new RefResolution(RefMatch.Parent, b, parent, missing);
            }
            return new RefResolution(RefMatch.NotFound, -1, null, missing);
        }

        /// <summary>"п. 12 3)" → "п. 12"; anything else → null.</summary>
        public static string? ParentOf(string key)
        {
            var m = Regex.Match(key ?? "", @"^(п\. \d+(?:-\d+)?) \d+(?:-\d+)?\)$", RegexOptions.CultureInvariant);
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>True when a question's rule_ref points into this key (the key itself or one of its subpoints).</summary>
        public static bool RefersTo(string? ruleRef, string key)
            => PddText.SplitRefs(ruleRef).Any(p => p == key || ParentOf(p) == key);

        // ---------- sign codes in the text ----------

        /// <summary>
        /// Sign and marking codes the block mentions: the code(s) a line of appendix 1 or 2 starts with, and codes written
        /// right before «белгі…» / «таңба…» in the rest of the text. Only codes the catalog knows.
        /// </summary>
        public IReadOnlyList<SignRecord> CodesIn(int block, SignCatalog signs)
        {
            var result = new List<SignRecord>();
            if (block < 0 || block >= _blocks.Count || signs == null) return result;
            var b = _blocks[block];
            void Add(SignKind kind, string code)
            {
                var r = signs.Find(kind, code);
                if (r != null && !result.Contains(r)) result.Add(r);
            }
            foreach (var a in b.Anchors)
            {
                if (a.StartsWith("1-қосымша, ", StringComparison.Ordinal)) Add(SignKind.Sign, a.Substring(11));
                else if (a.StartsWith("2-қосымша, ", StringComparison.Ordinal)) Add(SignKind.Marking, a.Substring(11));
            }
            foreach (Match m in CodeListBeforeWord.Matches(b.Text))
            {
                var kind = m.Groups[2].Value.StartsWith("таңба", StringComparison.OrdinalIgnoreCase) ? SignKind.Marking : SignKind.Sign;
                foreach (Match c in CodeRe.Matches(m.Groups[1].Value)) Add(kind, c.Value);
            }
            return result;
        }

        /// <summary>Short label of an anchor for bookmarks and titles: "12-тармақ", "12-тармақ, 3) тармақша", "3.24 белгісі".</summary>
        public static string Label(string key)
        {
            if (key.StartsWith("п. ", StringComparison.Ordinal)) return Questions.RuleRefFormat.Display(key);
            if (key.StartsWith("1-қосымша, ", StringComparison.Ordinal)) return key.Substring(11) + " белгісі";
            if (key.StartsWith("2-қосымша, ", StringComparison.Ordinal)) return key.Substring(11) + " таңбасы";
            return key;
        }

        /// <summary>The start of a block's text, for bookmark lists.</summary>
        public string Snippet(int block, int length = 90)
        {
            if (block < 0 || block >= _blocks.Count) return "";
            var t = _blocks[block].Text;
            return t.Length <= length ? t : t.Substring(0, length).TrimEnd() + "…";
        }

        internal static string Invariant(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
