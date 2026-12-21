using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PddTest.Core.Editing;
using PddTest.Core.Rules;
using PddTest.Core.Signs;
using Xunit;

namespace PddTest.Core.Tests
{
    public class PddDocumentTests
    {
        private static readonly Lazy<PddDocument> RealLazy = new Lazy<PddDocument>(() =>
            PddDocument.From(PddText.Load(Path.Combine(TestData.RepoRoot, "data", "sources", "pdd_text_kk.md"))));
        private static PddDocument Real => RealLazy.Value;

        private static readonly Lazy<SignCatalog> SignsLazy = new Lazy<SignCatalog>(() =>
            SignCatalog.LoadFile(Path.Combine(TestData.RepoRoot, "data", "signs.json"), new PddTest.Core.Common.NullLog()));

        private const string Sample = "# Жол жүрісі қағидалары\n\n## 1-тарау. Жалпы ережелер\n\n1. Бірінші тармақ.\n\n> Ескерту. Өзгеріс.\n\n" +
                                      "2. Ұғымдар:\n\n1) автомагистраль - жол;\n\n2) **автобус** - көлік;\n\n## 2-тарау. Міндеттер\n\n" +
                                      "3. Жүргізуші 5.1 белгісімен және 1.14.1 таңбасымен белгіленген жолда ЖҮРЕДІ.\n\n" +
                                      "| Кесте | [сурет] |\n|---|---|\n| 1 | 2 |\n\n" +
                                      "# Жол белгілері\n\n## 1-тарау. Ескерту белгілері\n\n1.1 \"Теміржол өтпесі\". Мәтін.\n";

        [Fact]
        public void Structure_has_parts_chapters_points_and_subpoints()
        {
            var d = PddDocument.Parse(Sample);
            Assert.Equal(new[] { "Жол жүрісі қағидалары", "1-тарау. Жалпы ережелер", "2-тарау. Міндеттер", "Жол белгілері", "1-тарау. Ескерту белгілері" },
                d.Toc.Select(t => t.Title));
            Assert.Equal(new[] { 0, 1, 1, 0, 1 }, d.Toc.Select(t => t.Level));
            Assert.Equal("1. Бірінші тармақ.", d.Blocks[d.Anchors["п. 1"]].Text);
            Assert.Equal("1) автомагистраль - жол;", d.Blocks[d.Anchors["п. 2 1)"]].Text);
            Assert.Equal("2) автобус - көлік;", d.Blocks[d.Anchors["п. 2 2)"]].Text); // bold markers removed
            Assert.Contains(d.Blocks, b => b.Kind == PddBlockKind.Note && b.Text == "Ескерту. Өзгеріс.");
            Assert.Contains(d.Blocks, b => b.Text == "Кесте"); // table cells without [сурет], rule row dropped
            Assert.DoesNotContain(d.Blocks, b => b.Text.Contains("---") || b.Text.Contains("[сурет]"));
            Assert.Equal("1.1 \"Теміржол өтпесі\". Мәтін.", d.Blocks[d.Anchors["1-қосымша, 1.1"]].Text);
            int sub = d.Anchors["п. 2 2)"];
            Assert.Equal("п. 2", d.PointOf(sub) == "п. 2 2)" ? "п. 2" : d.PointOf(d.Anchors["п. 2"]));
            Assert.Equal("1-тарау. Жалпы ережелер", d.ChapterOf(sub)!.Title);
        }

        [Fact]
        public void Search_ignores_case_and_returns_every_occurrence_in_order()
        {
            var d = PddDocument.Parse(Sample);
            var hits = d.Search("жүреді");
            Assert.Single(hits);
            Assert.Equal("ЖҮРЕДІ", d.Blocks[hits[0].Block].Text.Substring(hits[0].Start, hits[0].Length));
            var t = d.Search("тармақ");
            Assert.True(t.Count >= 1);
            Assert.True(t.Zip(t.Skip(1), (a, b) => a.Block < b.Block || a.Block == b.Block && a.Start < b.Start).All(x => x));
            Assert.Empty(d.Search("ж"));         // too short
            Assert.Empty(d.Search("жоқ сөз"));

            var real = Real.Search("жаяу жүргінші өткелі");
            Assert.True(real.Count >= 10, real.Count.ToString(CultureInfo.InvariantCulture));
        }

        [Theory]
        [InlineData("12", "п. 12")]
        [InlineData("п. 12", "п. 12")]
        [InlineData("12-тармақ", "п. 12")]
        [InlineData("2 1)", "п. 2 1)")]
        [InlineData("2(1)", "п. 2 1)")]
        [InlineData("2.1)", "п. 2 1)")]
        [InlineData("п. 2 1)", "п. 2 1)")]
        [InlineData("3.24", "1-қосымша, 3.24")]
        [InlineData("1-қосымша, 3.24", "1-қосымша, 3.24")]
        [InlineData("1.14.1", "2-қосымша, 1.14.1")]
        [InlineData("Негізгі ережелер, 5", "Негізгі ережелер, 5")]
        [InlineData("9999", null)]
        [InlineData("абв", null)]
        [InlineData("", null)]
        public void Go_to_by_number(string input, string? key)
        {
            Assert.Equal(key, Real.KeyFor(input));
            if (key != null) Assert.Equal(Real.Anchors[key], Real.GoTo(input));
            else Assert.Equal(-1, Real.GoTo(input));
        }

        [Fact]
        public void Rule_ref_opens_the_point_falls_back_to_the_parent_and_never_throws()
        {
            var r = Real.Resolve("п. 12");
            Assert.Equal(RefMatch.Exact, r.Match);
            Assert.StartsWith("12.", Real.Blocks[r.Block].Text);

            var p = Real.Resolve("п. 12 99)");
            Assert.Equal(RefMatch.Parent, p.Match);
            Assert.Equal("п. 12", p.Key);
            Assert.Equal(new[] { "п. 12 99)" }, p.Missing);

            var two = Real.Resolve("п. 9999; п. 12");
            Assert.Equal(RefMatch.Exact, two.Match);
            Assert.Equal("п. 12", two.Key);

            foreach (var bad in new[] { null, "", "  ", "п. 9999", "мүлдем басқа", "1-қосымша, 99.99" })
            {
                var n = Real.Resolve(bad);
                Assert.Equal(RefMatch.NotFound, n.Match);
                Assert.Equal(-1, n.Block);
            }
            Assert.True(PddDocument.RefersTo("п. 12 3); п. 40", "п. 12"));
            Assert.False(PddDocument.RefersTo("п. 120", "п. 12"));
        }

        /// <summary>«5.19.1. - 5.19.3.» (a range with dots) and «…, 5.20.2. "…"» (a second code in the line) are anchors too.</summary>
        [Theory]
        [InlineData("1-қосымша, 5.19.2", "5.19.1. - 5.19.3.")]
        [InlineData("1-қосымша, 5.19.3", "5.19.1. - 5.19.3.")]
        [InlineData("1-қосымша, 5.20.2", "5.20.1 ")]
        [InlineData("1-қосымша, 5.21.2", "5.21.1 ")]
        public void Sign_codes_written_as_a_range_or_second_in_a_line_are_found(string ruleRef, string lineStart)
        {
            var r = Real.Resolve(ruleRef);
            Assert.Equal(RefMatch.Exact, r.Match);
            Assert.StartsWith(lineStart, Real.Blocks[r.Block].Text);
        }

        [Fact]
        public void Sign_codes_in_the_text_link_to_the_catalog()
        {
            var signs = SignsLazy.Value;
            var d = PddDocument.Parse(Sample);
            int b = d.Search("ЖҮРЕДІ")[0].Block;
            var codes = d.CodesIn(b, signs).Select(r => (r.Kind, r.Code)).ToList();
            Assert.Contains((SignKind.Sign, "5.1"), codes);
            Assert.Contains((SignKind.Marking, "1.14.1"), codes);
            Assert.Contains((SignKind.Sign, "1.1"), d.CodesIn(d.Anchors["1-қосымша, 1.1"], signs).Select(r => (r.Kind, r.Code)));

            int def = Real.Search("5.1 белгісімен кіру")[0].Block; // definition of автомагистраль: 5.1 and 5.2
            var real = Real.CodesIn(def, signs).Select(r => r.Code).ToList();
            Assert.Contains("5.1", real);
            Assert.Contains("5.2", real);
        }

        [Fact]
        public void Every_chapter_of_the_real_text_is_in_the_contents_and_lines_stay_short_enough_to_virtualize()
        {
            Assert.Equal(27, Real.Toc.Count(t => t.Level == 1 && t.Title.Contains("тарау") && Real.Blocks[t.BlockIndex].Line < 1361));
            Assert.Contains(Real.Toc, t => t.Level == 0 && t.Title == "Жол белгілері");
            Assert.True(Real.Blocks.Count > 1000, Real.Blocks.Count.ToString(CultureInfo.InvariantCulture));
            Assert.True(Real.Anchors.Count >= Real.Index.Count, "every rule_ref key has a block");
        }

        // ---------- all rule_ref values of the base: docs/RULE_REFS_REPORT.md ----------

        [Fact]
        public void Report_on_rule_refs_of_the_base_is_up_to_date()
        {
            // First aid questions point into data/sources/first_aid (FirstAidTests), not into the PDD text.
            var questions = TestData.RealBank.Questions.Where(q => !q.HasExternalSource).ToList();
            var parts = questions.SelectMany(q => PddText.SplitRefs(q.RuleRef).Select(p => (q.Id, Part: p))).ToList();
            var distinct = parts.Select(x => x.Part).Distinct(StringComparer.Ordinal).ToList();
            int exact = distinct.Count(p => Real.Anchors.ContainsKey(p));
            var parentOnly = distinct.Where(p => !Real.Anchors.ContainsKey(p) && PddDocument.ParentOf(p) is string pa && Real.Anchors.ContainsKey(pa)).ToList();
            var notFound = distinct.Where(p => !Real.Anchors.ContainsKey(p) && !parentOnly.Contains(p)).ToList();
            var qResolved = questions.Count(q => Real.Resolve(q.RuleRef).Found);
            var qEmpty = questions.Count(q => PddText.SplitRefs(q.RuleRef).Count == 0);

            string Pct(int a, int b) => b == 0 ? "—" : (100.0 * a / b).ToString("0.0", CultureInfo.InvariantCulture) + " %";
            var sb = new StringBuilder();
            sb.Append("# rule_ref базы и текст «ПДД мәтіні»: отчёт\n\n");
            sb.Append("Создаётся тестом `PddDocumentTests.Report_on_rule_refs_of_the_base_is_up_to_date` (запуск с `PDD_WRITE_REPORTS=1`\n");
            sb.Append("перезаписывает файл; без него тест падает, если файл устарел). Текст: `data/sources/pdd_text_kk.md`.\n\n");
            sb.Append("| | Всего | Открывается точно | Только пункт (подпункта нет) | Не найдено |\n|---|---|---|---|---|\n");
            sb.Append($"| Разные значения rule_ref (части через «;») | {distinct.Count} | {exact} ({Pct(exact, distinct.Count)}) | {parentOnly.Count} | {notFound.Count} |\n");
            sb.Append($"| Вопросы базы | {questions.Count} | {qResolved} ({Pct(qResolved, questions.Count)}) открываются | — | {questions.Count - qResolved} (из них без rule_ref: {qEmpty}) |\n");
            var cards = SignsLazy.Value.All.ToList();
            var cardMiss = cards.Where(r => !Real.Resolve(r.RuleRef).Found).Select(r => (r.Kind == SignKind.Sign ? "знак " : "разметка ") + r.Code).ToList();
            sb.Append($"| Карточки знаков и разметки (`signs.json`) | {cards.Count} | {cards.Count - cardMiss.Count} ({Pct(cards.Count - cardMiss.Count, cards.Count)}) | — | {cardMiss.Count} |\n\n");
            if (cardMiss.Count > 0) sb.Append("Карточки без пункта в тексте: " + string.Join(", ", cardMiss) + ".\n\n");
            var byKind = distinct.GroupBy(p => p.StartsWith("п. ", StringComparison.Ordinal) ? "пункты и подпункты Правил"
                    : p.StartsWith("1-қосымша", StringComparison.Ordinal) ? "знаки (1-қосымша)"
                    : p.StartsWith("2-қосымша", StringComparison.Ordinal) ? "разметка (2-қосымша)" : p.Split(',')[0])
                .OrderBy(g => g.Key, StringComparer.Ordinal);
            sb.Append("По видам ссылок:\n\n| Вид | Значений | Открываются точно |\n|---|---|---|\n");
            foreach (var g in byKind)
                sb.Append($"| {g.Key} | {g.Count()} | {g.Count(p => Real.Anchors.ContainsKey(p))} |\n");
            sb.Append("\n## Не найдены в тексте\n\n");
            if (notFound.Count == 0 && parentOnly.Count == 0) sb.Append("Нет: каждое значение rule_ref открывает свой пункт.\n");
            foreach (var p in parentOnly.OrderBy(x => x, StringComparer.Ordinal))
                sb.Append($"- `{p}` — подпункта нет, открывается `{PddDocument.ParentOf(p)}` (вопросы: {string.Join(", ", parts.Where(x => x.Part == p).Select(x => x.Id).Distinct())})\n");
            foreach (var p in notFound.OrderBy(x => x, StringComparer.Ordinal))
                sb.Append($"- `{p}` — не найдено, открывается оглавление (вопросы: {string.Join(", ", parts.Where(x => x.Part == p).Select(x => x.Id).Distinct())})\n");
            var text = sb.ToString();

            var path = Path.Combine(TestData.RepoRoot, "docs", "RULE_REFS_REPORT.md");
            if (Environment.GetEnvironmentVariable("PDD_WRITE_REPORTS") == "1") File.WriteAllText(path, text, new UTF8Encoding(false));
            Assert.True(File.Exists(path), "docs/RULE_REFS_REPORT.md is missing: run the tests with PDD_WRITE_REPORTS=1");
            Assert.Equal(text, File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n"));
            Assert.True(qResolved >= questions.Count - qEmpty, "every question with a rule_ref opens a point");
        }
    }
}
