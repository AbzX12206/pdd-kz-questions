using System;
using System.Collections.Generic;
using System.Linq;
using PddTest.Core.Options;
using PddTest.Core.Questions;

namespace PddTest.Core.Editing
{
    public enum IssueSeverity
    {
        /// <summary>Blocks saving.</summary>
        Error,

        /// <summary>Shown, does not block saving.</summary>
        Warning,
    }

    /// <summary>Problem codes; the UI shows "S.Editor.Issue.&lt;code&gt;" from Strings.kk.xaml.</summary>
    public enum IssueCode
    {
        EmptyTopic,
        EmptyText,
        TooFewOptions,
        TooManyOptions,
        EmptyOption,
        DuplicateOption,
        NoCorrect,
        BadDifficulty,
        PinnedNotLast,
        RuleRefMissing,
        RuleRefRemoved,
        RuleRefNotFound,
        SimilarQuestion,
        BadFigure,
        FiguresShuffled,
    }

    public sealed class ValidationIssue
    {
        public ValidationIssue(IssueSeverity severity, IssueCode code, int option = -1, string arg = "", double score = 0)
        {
            Severity = severity;
            Code = code;
            Option = option;
            Arg = arg;
            Score = score;
        }

        public IssueSeverity Severity { get; }
        public IssueCode Code { get; }

        /// <summary>0-based option index for option problems, otherwise -1.</summary>
        public int Option { get; }

        /// <summary>Id of the similar question, the unknown reference and so on.</summary>
        public string Arg { get; }

        public double Score { get; }
        public bool IsError => Severity == IssueSeverity.Error;

        public override string ToString() => Severity + " " + Code + (Option >= 0 ? " #" + (Option + 1) : "") + (Arg.Length > 0 ? " " + Arg : "");
    }

    /// <summary>
    /// The rules of scripts/validate.py that apply to one question typed in the editor. Errors block saving,
    /// warnings do not.
    /// </summary>
    public sealed class QuestionValidator
    {
        private readonly OptionShuffler _pins;
        private readonly PddText _text;
        private readonly double _threshold;

        public QuestionValidator(OptionShuffler pins, PddText text, double similarityThreshold = TextSimilarity.DefaultThreshold)
        {
            _pins = pins;
            _text = text;
            _threshold = similarityThreshold;
        }

        /// <param name="draft">The question as typed.</param>
        /// <param name="original">The source-base version of an edited question; null for the user's own question.</param>
        /// <param name="others">Questions to compare with for near-duplicates (the draft's own id is skipped).</param>
        public IReadOnlyList<ValidationIssue> Validate(QuestionDraft draft, Question? original, IEnumerable<Question>? others)
        {
            var list = new List<ValidationIssue>();
            void Err(IssueCode c, int o = -1, string a = "") => list.Add(new ValidationIssue(IssueSeverity.Error, c, o, a));
            void Warn(IssueCode c, int o = -1, string a = "", double s = 0) => list.Add(new ValidationIssue(IssueSeverity.Warning, c, o, a, s));

            if (string.IsNullOrWhiteSpace(draft.Topic)) Err(IssueCode.EmptyTopic);
            if (string.IsNullOrWhiteSpace(draft.Text)) Err(IssueCode.EmptyText);

            var opts = draft.Options;
            if (opts.Count < QuestionLoader.MinOptions) Err(IssueCode.TooFewOptions);
            if (opts.Count > QuestionLoader.MaxOptions) Err(IssueCode.TooManyOptions);
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < opts.Count; i++)
            {
                var o = (opts[i] ?? "").Trim();
                if (o.Length == 0)
                {
                    Err(IssueCode.EmptyOption, i);
                    continue;
                }
                var key = o.ToLowerInvariant();
                if (seen.ContainsKey(key)) Err(IssueCode.DuplicateOption, i);
                else seen[key] = i;
            }
            if (draft.Correct < 0 || draft.Correct >= opts.Count) Err(IssueCode.NoCorrect);
            if (draft.Difficulty < 1 || draft.Difficulty > 3) Err(IssueCode.BadDifficulty);

            // "барлығы дұрыс" and the like must stay at the end (the quiz keeps them last anyway).
            bool pinnedSeen = false;
            for (int i = 0; i < opts.Count; i++)
            {
                bool pinned = _pins.IsPinned(opts[i] ?? "");
                if (pinned) pinnedSeen = true;
                else if (pinnedSeen)
                {
                    int first = Enumerable.Range(0, i).First(k => _pins.IsPinned(opts[k] ?? ""));
                    Warn(IssueCode.PinnedNotLast, first);
                    break;
                }
            }

            // Numbered pictures: up to 4, each with label 1..4 (no repeats), a known kind and a reference.
            var labels = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < draft.Figures.Count; i++)
            {
                var f = draft.Figures[i];
                if (!f.IsValid || !labels.Add(f.Label) || i >= QuestionFigure.MaxCount) Err(IssueCode.BadFigure, -1, (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            // Options that name the pictures («1-сурет», «екеуінде де») must not be shuffled.
            if (draft.Figures.Count > 0 && draft.ShuffleOptions) Warn(IssueCode.FiguresShuffled);

            var refs = PddText.SplitRefs(draft.RuleRef);
            if (refs.Count == 0)
            {
                if (original == null) Warn(IssueCode.RuleRefMissing);
                else if (PddText.SplitRefs(original.RuleRef).Count > 0) Warn(IssueCode.RuleRefRemoved);
            }
            else if (_text.Count > 0)
            {
                foreach (var r in _text.Unknown(draft.RuleRef)) Warn(IssueCode.RuleRefNotFound, -1, r);
            }

            if (others != null && !string.IsNullOrWhiteSpace(draft.Text))
            {
                var similar = MostSimilar(draft, others);
                if (similar != null) Warn(IssueCode.SimilarQuestion, -1, similar.Value.Id, similar.Value.Score);
            }
            return list;
        }

        /// <summary>The most similar other question at or above the threshold (validate.py near-duplicate rule).</summary>
        public (string Id, double Score)? MostSimilar(QuestionDraft draft, IEnumerable<Question> others)
        {
            var key = TextSimilarity.KeyText(draft.Text, draft.Options, draft.Correct);
            if (key.Length == 0) return null;
            (string, double)? best = null;
            foreach (var q in others)
            {
                if (q.Id == draft.Id) continue;
                var other = TextSimilarity.KeyText(q.Text, q.Options, q.Correct);
                var r = TextSimilarity.PairRatio(key, other, _threshold);
                if (r >= _threshold && (best == null || r > best.Value.Item2)) best = (q.Id, r);
            }
            return best;
        }

        public static bool HasErrors(IEnumerable<ValidationIssue> issues) => issues.Any(i => i.IsError);
    }
}
