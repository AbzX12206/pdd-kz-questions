using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PddTest.Core.Questions;
using PddTest.Core.Reports;
using PddTest.Core.Signs;
using Xunit;

namespace PddTest.Core.Tests
{
    public class IssueReportTests
    {
        private static readonly IssueReportSettings Settings = IssueReportSettings.Default;

        private static Question Q(string text, params string[] options)
            => new Question("obgon-012", "obgon", "norm", text, options, 1, "Түсініктеме", "1-тарау, 12-тармақ", 2,
                Array.Empty<string>(), false, new[] { "all" }, "ok", false, "2026-11-03");

        private static Dictionary<string, string> Query(string url)
        {
            var q = url.Substring(url.IndexOf('?') + 1);
            return q.Split('&').Select(p => p.Split(new[] { '=' }, 2))
                .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        }

        [Fact]
        public void Url_points_to_the_new_issue_page_of_the_configured_repository_and_round_trips_kazakh_text()
        {
            var q = Q("Басып озуға қай жағдайда тыйым салынады? Әңгүөқұһі", "Бірінші нұсқа", "Екінші «нұсқа» & 50%", "Үшінші? #");
            var r = IssueReportBuilder.ForQuestion(Settings, q, "Басып озу", "0.3.0", "2026-11-03");

            Assert.StartsWith("https://github.com/AbzX12206/pdd-kz-questions/issues/new?", r.Url);
            // Only unreserved ASCII characters and percent escapes: nothing for the browser or shell to misread.
            Assert.Matches("^[A-Za-z0-9:/._~?&=%-]+$", r.Url);
            Assert.DoesNotContain("Ә", r.Url);
            var query = Query(r.Url);
            Assert.Equal(r.Title, query["title"]);
            Assert.Equal(r.Body, query["body"]);
            Assert.Equal("wrong-answer", query["labels"]);
            Assert.Contains("Әңгүөқұһі", query["body"]);
            Assert.Contains("Екінші «нұсқа» & 50%", query["body"]);
        }

        [Fact]
        public void Body_has_every_field_of_the_template()
        {
            var q = Q("Сұрақ мәтіні?", "А", "Б", "В");
            var r = IssueReportBuilder.ForQuestion(Settings, q, "Басып озу", "0.3.0", "2026-11-03");
            foreach (var field in new[] { "**Сұрақ id:** obgon-012", "**Тақырып:** Басып озу", "**Сұрақ мәтіні:** Сұрақ мәтіні?",
                         "**Жауап нұсқалары:**", "1. А", "2. Б", "3. В", "**Дұрыс деп белгіленген:** 2. Б",
                         "**Қағидалар тармағы (rule_ref):** 1-тарау, 12-тармақ", "**Қолданба нұсқасы:** 0.3.0",
                         "**Базаның нұсқасы (pdd_edition):** 2026-11-03", IssueReportBuilder.CommentLine })
                Assert.Contains(field, r.Body);
            Assert.False(r.Shortened);
            Assert.Equal(r.Title + "\n\n" + r.Body, r.ClipboardText);

            // The repository's issue template asks for the same fields.
            var template = File.ReadAllText(Path.Combine(TestData.RepoRoot, ".github", "ISSUE_TEMPLATE", Settings.Template));
            foreach (var label in new[] { "Сұрақ id", "Тақырып", "Сұрақ мәтіні", "Жауап нұсқалары", "Дұрыс деп белгіленген",
                         "rule_ref", "Қолданба нұсқасы", "pdd_edition", "Сіздің түсініктемеңіз", "Белгі коды" })
                Assert.Contains(label, template);
        }

        [Fact]
        public void Too_long_text_is_shortened_to_the_limit_and_keeps_the_id()
        {
            var longText = string.Concat(Enumerable.Repeat("Жүргізуші қиылыста бағдаршамның сигналына қарамастан ", 120));
            var q = Q(longText, "Нұсқа бір", "Нұсқа екі", "Нұсқа үш");
            var r = IssueReportBuilder.ForQuestion(Settings, q, "Басып озу", "0.3.0", "2026-11-03");
            Assert.True(r.Url.Length <= Settings.MaxUrlLength, r.Url.Length.ToString());
            Assert.True(r.Shortened);
            var body = Query(r.Url)["body"];
            Assert.Contains("obgon-012", body);
            Assert.Contains("мәтін қысқартылды", body);
            Assert.Contains("2. Нұсқа екі", body);
            Assert.Contains(IssueReportBuilder.CommentLine, body);

            // A tiny limit (bad config) still gives a valid, short address.
            var tiny = new IssueReportSettings(Settings.RepoUrl, Settings.Template, Settings.Labels, 1000);
            var t = IssueReportBuilder.ForQuestion(tiny, Q(longText, longText, longText), "Т", "0.3.0", "2026-11-03");
            Assert.True(t.Url.Length <= 1000, t.Url.Length.ToString());
            Assert.Contains("obgon-012", Query(t.Url)["body"]);
        }

        [Fact]
        public void Real_questions_all_fit_and_never_carry_personal_data()
        {
            var machine = Environment.MachineName;
            var user = Environment.UserName;
            var temp = Path.GetTempPath();
            foreach (var q in TestData.RealBank.Questions)
            {
                var r = IssueReportBuilder.ForQuestion(Settings, q, "Тақырып", "0.3.0", q.PddEdition);
                Assert.True(r.Url.Length <= Settings.MaxUrlLength, q.Id);
                var text = Query(r.Url)["body"] + Query(r.Url)["title"];
                if (machine.Length > 3) Assert.DoesNotContain(machine, text, StringComparison.OrdinalIgnoreCase);
                if (user.Length > 3) Assert.DoesNotContain(user, text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(temp, text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("AppData", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(":\\", text);
                // Only the fields of the template: no answers, statistics or notes of the user.
                var labels = text.Split('\n').Where(l => l.StartsWith("**")).Select(l => l.Substring(0, l.IndexOf(":**") + 3)).ToList();
                Assert.All(labels, l => Assert.Contains(l, AllowedLabels));
            }
        }

        private static readonly string[] AllowedLabels =
        {
            "**Сұрақ id:**", "**Тақырып:**", "**Сұрақ мәтіні:**", "**Жауап нұсқалары:**", "**Дұрыс деп белгіленген:**",
            "**Қағидалар тармағы (rule_ref):**", "**Қолданба нұсқасы:**", "**Базаның нұсқасы (pdd_edition):**", "**Сіздің түсініктемеңіз:**",
            "**Белгі коды:**", "**Атауы:**",
        };

        [Fact]
        public void Sign_report_has_code_name_and_versions()
        {
            var s = new SignRecord { Code = "3.24", Kind = SignKind.Sign, Name = "Ең жоғары жылдамдықты шектеу", RuleRef = "1-қосымша, 3.24" };
            var r = IssueReportBuilder.ForSign(Settings, s, "0.3.0", "2026-11-03");
            var body = Query(r.Url)["body"];
            Assert.Contains("**Белгі коды:** 3.24 (жол белгісі)", body);
            Assert.Contains("**Атауы:** Ең жоғары жылдамдықты шектеу", body);
            Assert.Contains("**Қолданба нұсқасы:** 0.3.0", body);
            Assert.Contains("**Базаның нұсқасы (pdd_edition):** 2026-11-03", body);
            Assert.Contains(IssueReportBuilder.CommentLine, body);
            Assert.Equal("Белгі 3.24: қате", r.Title);
            var labels = body.Split('\n').Where(l => l.StartsWith("**")).Select(l => l.Substring(0, l.IndexOf(":**") + 3));
            Assert.All(labels, l => Assert.Contains(l, AllowedLabels));
        }

        [Fact]
        public void Repository_and_template_come_from_config_json()
        {
            var cfg = DataConfig.LoadFile(TestData.ConfigPath);
            Assert.Equal("https://github.com/AbzX12206/pdd-kz-questions", cfg.IssueReport.RepoUrl);
            Assert.Equal("wrong_answer.md", cfg.IssueReport.Template);
            Assert.True(cfg.IssueReport.IsUsable);
            Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, ".github", "ISSUE_TEMPLATE", cfg.IssueReport.Template)));

            using var other = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
                "{\"issue_report\":{\"repo_url\":\"https://example.org/x/y/\",\"labels\":\"\",\"max_url_length\":3000}}"));
            var c2 = DataConfig.Load(other);
            Assert.Equal("https://example.org/x/y", c2.IssueReport.RepoUrl);
            Assert.Equal(3000, c2.IssueReport.MaxUrlLength);
            var r = IssueReportBuilder.ForQuestion(c2.IssueReport, Q("С?", "А", "Б"), "Т", "0.3.0", "2026-11-03");
            Assert.StartsWith("https://example.org/x/y/issues/new?title=", r.Url);
            Assert.DoesNotContain("labels=", r.Url);
        }
    }
}
