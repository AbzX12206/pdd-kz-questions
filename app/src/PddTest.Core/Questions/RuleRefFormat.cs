using System.Text.RegularExpressions;

namespace PddTest.Core.Questions
{
    /// <summary>
    /// Readable form of rule_ref for display (the base itself is not changed):
    /// "п. 9 8)" → "9-тармақ, 8) тармақша"; "п. 48" → "48-тармақ"; "п. 2 52); п. 2 10)" → each part;
    /// anything else (annexes, "Негізгі ережелер, 9") is shown as it is.
    /// </summary>
    public static class RuleRefFormat
    {
        private static readonly Regex Point = new Regex(@"^\s*п\.\s*(\d+(?:\.\d+)*)\s*(?:(\d+(?:-\d+)?)\))?\s*$", RegexOptions.CultureInvariant);

        public static string Display(string? ruleRef)
        {
            if (string.IsNullOrWhiteSpace(ruleRef)) return "";
            var parts = ruleRef!.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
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
