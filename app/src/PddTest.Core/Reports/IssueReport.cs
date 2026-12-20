using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PddTest.Core.Questions;
using PddTest.Core.Signs;

namespace PddTest.Core.Reports
{
    /// <summary>
    /// Where error reports go: the "issue_report" section of data/config.json (the only place the repository
    /// address and the issue template are kept).
    /// </summary>
    public sealed class IssueReportSettings
    {
        public IssueReportSettings(string repoUrl, string template, string labels, int maxUrlLength)
        {
            RepoUrl = (repoUrl ?? "").Trim().TrimEnd('/');
            Template = template ?? "";
            Labels = labels ?? "";
            MaxUrlLength = maxUrlLength < 1000 ? 1000 : maxUrlLength;
        }

        /// <summary>Used when config.json has no "issue_report" section.</summary>
        public static IssueReportSettings Default { get; } =
            new IssueReportSettings("https://github.com/AbzX12206/pdd-kz-questions", "wrong_answer.md", "wrong-answer", 8000);

        public string RepoUrl { get; }

        /// <summary>
        /// Name of the issue template in .github/ISSUE_TEMPLATE. The body below repeats its fields; the template itself
        /// is not passed in the URL, because GitHub may then ignore the prefilled body.
        /// </summary>
        public string Template { get; }

        public string Labels { get; }

        /// <summary>The whole URL is kept under this length (GitHub and browsers refuse very long addresses).</summary>
        public int MaxUrlLength { get; }

        public bool IsUsable => RepoUrl.StartsWith("https://", StringComparison.Ordinal) && RepoUrl.Length > "https://".Length;
    }

    /// <summary>A prefilled error report: the text to copy and the address of the new-issue page.</summary>
    public sealed class IssueReport
    {
        public IssueReport(string title, string body, string url, bool shortened)
        {
            Title = title;
            Body = body;
            Url = url;
            Shortened = shortened;
        }

        public string Title { get; }
        public string Body { get; }
        public string Url { get; }

        /// <summary>True when the question text (or options) had to be shortened to fit the URL limit.</summary>
        public bool Shortened { get; }

        /// <summary>What "Көшіру" puts on the clipboard: the same title and body as in the URL.</summary>
        public string ClipboardText => Title + "\n\n" + Body;
    }

    /// <summary>
    /// Builds error reports from the question or sign data only. It gets no paths, machine or user names, answers or
    /// statistics, so none of them can end up in the report.
    /// </summary>
    public static class IssueReportBuilder
    {
        public const string CommentLine = "**Сіздің түсініктемеңіз:**";
        private const string Ellipsis = "…";

        /// <summary>Report about a question of the base (the caller does not offer it for the user's own questions).</summary>
        public static IssueReport ForQuestion(IssueReportSettings settings, Question q, string topicName, string appVersion, string pddEdition)
        {
            if (q == null) throw new ArgumentNullException(nameof(q));
            string title = "Қате сұрақ: " + q.Id;
            int textLimit = int.MaxValue, optionLimit = int.MaxValue;
            for (int attempt = 0; ; attempt++)
            {
                bool shortened = textLimit != int.MaxValue || optionLimit != int.MaxValue;
                var body = QuestionBody(q, topicName, appVersion, pddEdition, textLimit, optionLimit);
                var url = Url(settings, title, body);
                if (url.Length <= settings.MaxUrlLength) return new IssueReport(title, body, url, shortened);
                // Shorten the question text first, then the options; the id always stays, so the full text can be found.
                if (textLimit > 60) textLimit = textLimit == int.MaxValue ? Math.Max(60, q.Text.Length * 2 / 3) : Math.Max(60, textLimit * 2 / 3);
                else if (optionLimit > 30) optionLimit = optionLimit == int.MaxValue ? 120 : Math.Max(30, optionLimit * 2 / 3);
                else return HardCut(settings, title, body);
            }
        }

        /// <summary>Report about a road sign or marking.</summary>
        public static IssueReport ForSign(IssueReportSettings settings, SignRecord s, string appVersion, string pddEdition)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            string kind = s.Kind == SignKind.Sign ? "жол белгісі" : "жол таңбасы";
            string title = (s.Kind == SignKind.Sign ? "Белгі " : "Таңба ") + s.Code + ": қате";
            var b = new StringBuilder();
            b.Append("**Белгі коды:** ").Append(s.Code).Append(" (").Append(kind).Append(")\n");
            b.Append("**Атауы:** ").Append(OneLine(s.Name)).Append('\n');
            if (!string.IsNullOrWhiteSpace(s.RuleRef)) b.Append("**Қағидалар тармағы (rule_ref):** ").Append(OneLine(s.RuleRef)).Append('\n');
            Versions(b, appVersion, pddEdition);
            b.Append('\n').Append(CommentLine).Append("\n\n");
            var body = b.ToString();
            var url = Url(settings, title, body);
            return url.Length <= settings.MaxUrlLength ? new IssueReport(title, body, url, false) : HardCut(settings, title, body);
        }

        private static string QuestionBody(Question q, string topicName, string appVersion, string pddEdition, int textLimit, int optionLimit)
        {
            var b = new StringBuilder();
            b.Append("**Сұрақ id:** ").Append(q.Id).Append('\n');
            if (!string.IsNullOrWhiteSpace(topicName)) b.Append("**Тақырып:** ").Append(OneLine(topicName)).Append('\n');
            b.Append("**Сұрақ мәтіні:** ").Append(Cut(OneLine(q.Text), textLimit));
            if (textLimit != int.MaxValue && q.Text.Length > textLimit)
                b.Append(" (мәтін қысқартылды, толығы — ").Append(q.Id).Append(" сұрағында)");
            b.Append('\n');
            b.Append("**Жауап нұсқалары:**\n");
            for (int i = 0; i < q.Options.Count; i++)
                b.Append(i + 1).Append(". ").Append(Cut(OneLine(q.Options[i]), optionLimit)).Append('\n');
            if (q.Correct >= 0 && q.Correct < q.Options.Count)
                b.Append("**Дұрыс деп белгіленген:** ").Append(q.Correct + 1).Append(". ").Append(Cut(OneLine(q.Options[q.Correct]), optionLimit)).Append('\n');
            if (!string.IsNullOrWhiteSpace(q.RuleRef)) b.Append("**Қағидалар тармағы (rule_ref):** ").Append(OneLine(q.RuleRef)).Append('\n');
            Versions(b, appVersion, pddEdition);
            b.Append('\n').Append(CommentLine).Append("\n\n");
            return b.ToString();
        }

        private static void Versions(StringBuilder b, string appVersion, string pddEdition)
        {
            b.Append("**Қолданба нұсқасы:** ").Append(OneLine(appVersion)).Append('\n');
            b.Append("**Базаның нұсқасы (pdd_edition):** ").Append(OneLine(pddEdition)).Append('\n');
        }

        /// <summary>Address of the new-issue page with title, body and labels; every value is percent-encoded as UTF-8.</summary>
        public static string Url(IssueReportSettings settings, string title, string body)
        {
            var parts = new List<string> { "title=" + Encode(title), "body=" + Encode(body) };
            if (!string.IsNullOrWhiteSpace(settings.Labels)) parts.Add("labels=" + Encode(settings.Labels));
            return settings.RepoUrl + "/issues/new?" + string.Join("&", parts);
        }

        /// <summary>RFC 3986 percent-encoding (UTF-8), in pieces so that long texts never hit the runtime's length limit.</summary>
        public static string Encode(string s)
        {
            var sb = new StringBuilder(s.Length * 3);
            const int chunk = 8000;
            int i = 0;
            while (i < s.Length)
            {
                int n = Math.Min(chunk, s.Length - i);
                if (n < s.Length - i && char.IsHighSurrogate(s[i + n - 1])) n--; // do not split a surrogate pair
                sb.Append(Uri.EscapeDataString(s.Substring(i, n)));
                i += n;
            }
            return sb.ToString();
        }

        private static IssueReport HardCut(IssueReportSettings settings, string title, string body)
        {
            // Only reached with an unusually small limit: keep the start of the body (id, code) and the comment line.
            var tail = "\n" + Ellipsis + "\n\n" + CommentLine + "\n\n";
            int keep = body.Length;
            string url;
            string b;
            do
            {
                keep = keep * 3 / 4;
                b = body.Substring(0, keep) + tail;
                url = Url(settings, title, b);
            } while (url.Length > settings.MaxUrlLength && keep > 40);
            return new IssueReport(title, b, url, true);
        }

        private static string OneLine(string? s) => string.Join(" ", (s ?? "").Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim())).Trim();

        private static string Cut(string s, int limit)
        {
            if (limit == int.MaxValue || s.Length <= limit) return s;
            int n = limit;
            if (char.IsHighSurrogate(s[n - 1])) n--;
            return s.Substring(0, n).TrimEnd() + Ellipsis;
        }
    }
}
