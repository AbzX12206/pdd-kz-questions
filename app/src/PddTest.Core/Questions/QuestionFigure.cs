using System;
using System.Collections.Generic;

namespace PddTest.Core.Questions
{
    /// <summary>
    /// One picture of a question that compares several pictures («1-сурет», «2-сурет»): "figures" in questions.json.
    /// Kind "scene" — <see cref="Ref"/> is a scene id (data/scenes/&lt;ref&gt;.json); "sign" and "marking" — a code from
    /// signs.json (Appendix 1 or 2).
    /// </summary>
    public sealed class QuestionFigure
    {
        public const int MaxCount = 4;
        public static readonly IReadOnlyList<string> Kinds = new[] { "scene", "sign", "marking" };

        public QuestionFigure(string label, string kind, string @ref)
        {
            Label = label ?? "";
            Kind = kind ?? "";
            Ref = @ref ?? "";
        }

        /// <summary>The caption under the picture: "1", "2", "3" or "4".</summary>
        public string Label { get; }
        public string Kind { get; }
        public string Ref { get; }

        public bool IsValid => IsLabel(Label) && Array.IndexOf((string[])Kinds, Kind) >= 0 && Ref.Trim().Length > 0;

        public static bool IsLabel(string s) => s == "1" || s == "2" || s == "3" || s == "4";

        /// <summary>
        /// Editor text: one picture per line, "label kind ref" ("1 scene obshchie-101-1", "2 sign 2.4").
        /// Lines that do not parse become invalid figures, so the editor reports them instead of dropping them.
        /// </summary>
        public static List<QuestionFigure> ParseLines(string? text)
        {
            var list = new List<QuestionFigure>();
            foreach (var raw in (text ?? "").Split(new[] { '\n' }, StringSplitOptions.None))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                var parts = line.Split(new[] { ' ', '\t', ';', ',' }, StringSplitOptions.RemoveEmptyEntries);
                list.Add(parts.Length == 3 ? new QuestionFigure(parts[0], parts[1].ToLowerInvariant(), parts[2]) : new QuestionFigure("", "", line));
            }
            return list;
        }

        public static string FormatLines(IEnumerable<QuestionFigure> figures)
            => string.Join("\n", System.Linq.Enumerable.Select(figures, f => f.Label + " " + f.Kind + " " + f.Ref));

        public override bool Equals(object? obj)
            => obj is QuestionFigure f && f.Label == Label && f.Kind == Kind && f.Ref == Ref;

        public override int GetHashCode() => (Label + "|" + Kind + "|" + Ref).GetHashCode();

        public override string ToString() => Label + ":" + Kind + ":" + Ref;
    }
}
