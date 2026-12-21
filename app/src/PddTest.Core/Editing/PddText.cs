using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PddTest.Core.Editing
{
    /// <summary>
    /// The cached official Kazakh text of the Rules (data/sources/pdd_text_kk.md): which rule_ref values exist
    /// (the same index as build_ref_index in scripts/common.py) and the text fragment for one of them
    /// ("Тармақты ашу" in the editor).
    /// </summary>
    public sealed class PddText
    {
        private static readonly Regex PointRe = new Regex(@"^(\d+(?:-\d+)?)\. ", RegexOptions.CultureInvariant);
        private static readonly Regex SubRe = new Regex(@"^(\d+(?:-\d+)?)\) ", RegexOptions.CultureInvariant);
        private const string Code = @"\d+\.\d+(?:\.\d+)*";
        private static readonly Regex CodeRe = new Regex(Code, RegexOptions.CultureInvariant);
        private static readonly Regex CodeGroupRe = new Regex(@"^(" + Code + @"(?:\.?\s*(?:,|-|–|және)\s*" + Code + @")*)\.?(?=[\s\-–(""])", RegexOptions.CultureInvariant);
        private static readonly Regex SepRe = new Regex(Code + @"\.?\s*(,|-|–|және)?", RegexOptions.CultureInvariant);
        private static readonly Regex PairRe = new Regex("(" + Code + @")\.?\s+""[^""]+""", RegexOptions.CultureInvariant);

        private readonly Dictionary<string, (int Start, int End)> _refs = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        private readonly string[] _lines;

        public const int MaxFragmentLength = 4000;

        private PddText(string[] lines)
        {
            _lines = lines;
            Build();
        }

        public static PddText Empty { get; } = new PddText(Array.Empty<string>());

        public static PddText Load(string path) => File.Exists(path) ? Parse(File.ReadAllText(path, Encoding.UTF8)) : Empty;

        public static PddText Parse(string text) => new PddText(text.Replace("\r\n", "\n").Split('\n'));

        public int Count => _refs.Count;

        public IEnumerable<string> Refs => _refs.Keys;

        public bool Contains(string reference) => _refs.ContainsKey(reference.Trim());

        /// <summary>The source lines (data/sources/pdd_text_kk.md) the index refers to.</summary>
        public IReadOnlyList<string> Lines => _lines;

        /// <summary>First line of a reference (0-based) and the line after its end.</summary>
        public bool TryGetRange(string reference, out int start, out int end)
        {
            if (_refs.TryGetValue((reference ?? "").Trim(), out var r)) { start = r.Start; end = r.End; return true; }
            start = end = -1;
            return false;
        }

        /// <summary>Every reference with its first line.</summary>
        public IEnumerable<KeyValuePair<string, int>> Starts => _refs.Select(p => new KeyValuePair<string, int>(p.Key, p.Value.Start));

        public static IReadOnlyList<string> SplitRefs(string? ruleRef)
            => (ruleRef ?? "").Split(';').Select(r => r.Trim()).Where(r => r.Length > 0).ToList();

        /// <summary>rule_ref parts that are not in the text (empty list = all found).</summary>
        /// <remarks>References into the first aid sources ("ДСМ-269 Стандарт, 7 3)") are not PDD points and are not reported.</remarks>
        public IReadOnlyList<string> Unknown(string? ruleRef)
            => SplitRefs(ruleRef).Where(r => !Contains(r) && !Questions.RuleRefFormat.IsExternal(r)).ToList();

        /// <summary>Text of every part of rule_ref that is found, parts separated by an empty line; "" when none.</summary>
        public string Fragment(string? ruleRef)
        {
            var sb = new StringBuilder();
            foreach (var r in SplitRefs(ruleRef))
            {
                if (!_refs.TryGetValue(r, out var range)) continue;
                if (sb.Length > 0) sb.Append("\n\n");
                for (int i = range.Start; i < range.End && i < _lines.Length; i++)
                {
                    var line = _lines[i].TrimEnd();
                    if (line.Length == 0 || line.StartsWith(">", StringComparison.Ordinal)) continue; // amendment notes
                    if (sb.Length > 0 && sb[sb.Length - 1] != '\n') sb.Append('\n');
                    sb.Append(line);
                }
                if (sb.Length > MaxFragmentLength) break;
            }
            var s = sb.ToString();
            return s.Length > MaxFragmentLength ? s.Substring(0, MaxFragmentLength) + " …" : s;
        }

        // ---------- index, as scripts/common.py build_ref_index ----------

        private void Build()
        {
            var sections = Sections();
            if (sections.TryGetValue("main", out var main))
            {
                string? point = null;
                string? pointKey = null, subKey = null;
                foreach (var i in main)
                {
                    var line = _lines[i];
                    if (line.StartsWith("## ", StringComparison.Ordinal))
                    {
                        Close(ref pointKey, i); Close(ref subKey, i);
                        continue;
                    }
                    var m = PointRe.Match(line);
                    if (m.Success)
                    {
                        int b = int.Parse(m.Groups[1].Value.Split('-')[0]);
                        if (point != null && b < int.Parse(point.Split('-')[0]))
                        {
                            // e.g. point 73 lists its subpoints as "1.", "2." in the official text
                            Close(ref subKey, i);
                            subKey = Open("п. " + point + " " + m.Groups[1].Value + ")", i);
                            continue;
                        }
                        Close(ref pointKey, i); Close(ref subKey, i);
                        point = m.Groups[1].Value;
                        pointKey = Open("п. " + point, i);
                        continue;
                    }
                    m = SubRe.Match(line);
                    if (m.Success && point != null)
                    {
                        Close(ref subKey, i);
                        subKey = Open("п. " + point + " " + m.Groups[1].Value + ")", i);
                    }
                }
                int end = main.Count > 0 ? main[main.Count - 1] + 1 : 0;
                Close(ref pointKey, end); Close(ref subKey, end);
            }

            foreach (var (sec, prefix) in new[] { ("signs", "1-қосымша"), ("marking", "2-қосымша") })
            {
                if (!sections.TryGetValue(sec, out var lines)) continue;
                foreach (var i in lines)
                {
                    var line = _lines[i];
                    foreach (var code in LeadingCodes(line)) OpenLine(prefix + ", " + code, i);
                    var pairs = PairRe.Matches(line).Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                    if (pairs.Count > 1 && line.StartsWith(pairs[0], StringComparison.Ordinal))
                        foreach (var code in pairs) OpenLine(prefix + ", " + code, i);
                }
            }

            foreach (var (sec, prefix) in new[] { ("basic", "Негізгі ережелер"), ("faults", "Ақаулар тізбесі") })
            {
                if (!sections.TryGetValue(sec, out var lines)) continue;
                string? key = null;
                foreach (var i in lines)
                {
                    var line = _lines[i];
                    if (line.StartsWith("#", StringComparison.Ordinal)) { Close(ref key, i); continue; }
                    var m = PointRe.Match(line);
                    if (m.Success)
                    {
                        Close(ref key, i);
                        key = Open(prefix + ", " + m.Groups[1].Value, i);
                    }
                }
                Close(ref key, lines.Count > 0 ? lines[lines.Count - 1] + 1 : 0);
            }
        }

        private string Open(string key, int line)
        {
            if (!_refs.ContainsKey(key)) _refs[key] = (line, -1);
            return key;
        }

        private void OpenLine(string key, int line)
        {
            if (!_refs.ContainsKey(key)) _refs[key] = (line, line + 1);
        }

        private void Close(ref string? key, int line)
        {
            if (key != null && _refs.TryGetValue(key, out var r) && r.End < 0) _refs[key] = (r.Start, line);
            key = null;
        }

        private Dictionary<string, List<int>> Sections()
        {
            var bounds = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            string? current = null;
            for (int i = 0; i < _lines.Length; i++)
            {
                var line = _lines[i];
                if (line.StartsWith("# ", StringComparison.Ordinal))
                {
                    var title = line.Substring(2).Trim();
                    if (title == "Жол жүрісі қағидалары") current = "main";
                    else if (title == "Жол белгілері") current = "signs";
                    else if (title.StartsWith("Жол таңбасы", StringComparison.Ordinal)) current = "marking";
                    else if (title.StartsWith("Көлік құралдарын пайдалануға рұқсат беру", StringComparison.Ordinal)) current = "basic";
                    else if (title.StartsWith("4-сурет", StringComparison.Ordinal)) current = "basic";
                    else if (title.StartsWith("Көлік құралдарын пайдалануға тыйым салынатын", StringComparison.Ordinal)) current = "faults";
                    else current = null;
                }
                if (current != null)
                {
                    if (!bounds.TryGetValue(current, out var list)) bounds[current] = list = new List<int>();
                    list.Add(i);
                }
            }
            return bounds;
        }

        private static List<string> LeadingCodes(string line)
        {
            var result = new List<string>();
            var m = CodeGroupRe.Match(line);
            if (!m.Success) return result;
            var group = m.Groups[1].Value;
            var codes = CodeRe.Matches(group).Cast<Match>().Select(x => x.Value).ToList();
            var seps = SepRe.Matches(group).Cast<Match>().Select(x => x.Groups[1].Value).ToList();
            for (int i = 0; i < codes.Count; i++)
            {
                result.Add(codes[i]);
                if (i + 1 < codes.Count && i < seps.Count && (seps[i] == "-" || seps[i] == "–"))
                {
                    var a = codes[i].Split('.');
                    var b = codes[i + 1].Split('.');
                    if (a.Length == b.Length && a.Take(a.Length - 1).SequenceEqual(b.Take(b.Length - 1))
                        && int.TryParse(a[a.Length - 1], out var from) && int.TryParse(b[b.Length - 1], out var to))
                    {
                        for (int n = from + 1; n < to; n++)
                            result.Add(string.Join(".", a.Take(a.Length - 1).Concat(new[] { n.ToString(System.Globalization.CultureInfo.InvariantCulture) })));
                    }
                }
            }
            return result;
        }
    }
}
