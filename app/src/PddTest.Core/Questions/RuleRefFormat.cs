using System.Text.RegularExpressions;

namespace PddTest.Core.Questions
{
    /// <summary>
    /// Readable form of rule_ref for display (the base itself is not changed):
    /// "п. 9 8)" → "9-тармақ, 8) тармақша"; "п. 48" → "48-тармақ"; "п. 2 52); п. 2 10)" → each part;
    /// first aid sources "ДСМ-269 Стандарт, 7 3)" → "ДСМ-269 Стандарт, 7-тармақ, 3) тармақша";
    /// anything else (annexes, "Негізгі ережелер, 9") is shown as it is.
    /// </summary>
    public static class RuleRefFormat
    {
        private static readonly Regex Point = new Regex(@"^\s*п\.\s*(\d+(?:\.\d+)*)\s*(?:(\d+(?:-\d+)?)\))?\s*$", RegexOptions.CultureInvariant);
        private static readonly Regex External = new Regex(@"^\s*(ДСМ-\d+[^,]*),\s*(\d+)\s*(?:(\d+)\))?\s*$", RegexOptions.CultureInvariant);

        /// <summary>True when every part of rule_ref points into a first aid source (data/sources/first_aid), not the PDD text.</summary>
        public static bool IsExternal(string? ruleRef)
        {
            if (string.IsNullOrWhiteSpace(ruleRef)) return false;
            foreach (var p in ruleRef!.Split(';'))
                if (p.Trim().Length > 0 && !p.TrimStart().StartsWith("ДСМ-", System.StringComparison.Ordinal)) return false;
            return true;
        }

        public static string Display(string? ruleRef)
        {
            if (string.IsNullOrWhiteSpace(ruleRef)) return "";
            var parts = ruleRef!.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                var e = External.Match(parts[i]);
                if (e.Success)
                {
                    parts[i] = e.Groups[1].Value.Trim() + ", " + e.Groups[2].Value + "-тармақ" + (e.Groups[3].Success ? ", " + e.Groups[3].Value + ") тармақша" : "");
                    continue;
                }
                var m = Point.Match(parts[i]);
                if (!m.Success) { parts[i] = parts[i].Trim(); continue; }
                parts[i] = m.Groups[2].Success
                    ? m.Groups[1].Value + "-тармақ, " + m.Groups[2].Value + ") тармақша"
                    : m.Groups[1].Value + "-тармақ";
            }
            return string.Join("; ", parts);
        }
    }
}
