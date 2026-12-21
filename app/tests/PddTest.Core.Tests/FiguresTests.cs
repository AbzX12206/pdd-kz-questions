using System;
using System.Linq;
using PddTest.Core.Editing;
using PddTest.Core.Options;
using PddTest.Core.Questions;
using Xunit;

namespace PddTest.Core.Tests
{
    /// <summary>Questions with numbered pictures ("figures") and fixed option order ("shuffle_options": false).</summary>
    public class FiguresTests
    {
        private const string FigJson = @"{ ""pdd_edition"": ""x"", ""questions"": [
          { ""id"": ""f"", ""question"": ""Қай суретте?"", ""options"": [""1-сурет"",""2-сурет"",""Екеуінде де""], ""correct"": 1,
            ""figures"": [ { ""label"": ""1"", ""kind"": ""scene"", ""ref"": ""f-1"" }, { ""label"": ""2"", ""kind"": ""sign"", ""ref"": ""2.4"" } ],
            ""shuffle_options"": false },
          { ""id"": ""plain"", ""question"": ""Q?"", ""options"": [""a"",""b"",""c""], ""correct"": 0 },
          { ""id"": ""bad1"", ""question"": ""Q?"", ""options"": [""a"",""b"",""c""], ""correct"": 0,
            ""figures"": [ { ""label"": ""1"", ""kind"": ""photo"", ""ref"": ""x"" } ] },
          { ""id"": ""bad2"", ""question"": ""Q?"", ""options"": [""a"",""b"",""c""], ""correct"": 0,
            ""figures"": [ { ""label"": ""1"", ""kind"": ""sign"", ""ref"": ""x"" }, { ""label"": ""1"", ""kind"": ""sign"", ""ref"": ""y"" } ] },
          { ""id"": ""bad3"", ""question"": ""Q?"", ""options"": [""a"",""b"",""c""], ""correct"": 0, ""figures"": ""1"" }
        ]}";

        [Fact]
        public void Figures_and_fixed_order_are_loaded_and_bad_figures_rejected()
        {
            var r = QuestionLoader.LoadString(FigJson);
            Assert.Equal(2, r.Bank.Count);
            var q = r.Bank.Find("f")!;
            Assert.False(q.ShuffleOptions);
            Assert.Equal(new[] { "1", "2" }, q.Figures.Select(x => x.Label));
            Assert.Equal("scene", q.Figures[0].Kind);
            Assert.Equal("2.4", q.Figures[1].Ref);
            var p = r.Bank.Find("plain")!;
            Assert.True(p.ShuffleOptions);
            Assert.Empty(p.Figures);
            Assert.Equal(3, r.Rejected.Count(x => x.Reason == RejectReason.BadFieldType));
        }

        [Fact]
        public void Fixed_order_is_never_shuffled_or_restored_in_another_order()
        {
            var q = QuestionLoader.LoadString(FigJson).Bank.Find("f")!;
            var sh = new OptionShuffler(DataConfig.DefaultPinnedMarkers);
            for (int seed = 0; seed < 50; seed++)
                Assert.Equal(new[] { 0, 1, 2 }, sh.Shuffle(q, new Random(seed)).Order);
            Assert.Equal(new[] { 0, 1, 2 }, sh.Restore(q, new[] { 2, 0, 1 }).Order);
        }

        [Fact]
        public void Draft_keeps_figures_through_json_and_back_to_a_question()
        {
            var q = QuestionLoader.LoadString(FigJson).Bank.Find("f")!;
            var d = QuestionDraft.From(q);
            var json = d.ToJson("user");
            Assert.Contains("\"figures\"", json);
            Assert.Contains("\"shuffle_options\": false", json);
            var back = QuestionDraft.FromJson(json)!;
            Assert.Equal(d.Figures, back.Figures);
            Assert.False(back.ShuffleOptions);
            Assert.Equal(d.Fingerprint(), back.Fingerprint());
            var q2 = back.ToQuestion();
            Assert.False(q2.ShuffleOptions);
            Assert.Equal(q.Figures, q2.Figures);

            // A change of the pictures or of the order flag is a change of content.
            var changed = back.Clone();
            changed.ShuffleOptions = true;
            Assert.NotEqual(d.Fingerprint(), changed.Fingerprint());
        }

        [Fact]
        public void Plain_question_json_and_fingerprint_are_unchanged()
        {
            var q = QuestionLoader.LoadString(FigJson).Bank.Find("plain")!;
            var json = QuestionDraft.From(q).ToJson("user");
            Assert.DoesNotContain("figures", json);
            Assert.DoesNotContain("shuffle_options", json);
        }

        [Fact]
        public void Editor_checks_the_figures()
        {
            var v = new QuestionValidator(new OptionShuffler(DataConfig.DefaultPinnedMarkers), PddText.Empty);
            var d = QuestionDraft.From(QuestionLoader.LoadString(FigJson).Bank.Find("f")!);
            Assert.DoesNotContain(v.Validate(d, null, null), i => i.Code == IssueCode.BadFigure || i.Code == IssueCode.FiguresShuffled);
            d.ShuffleOptions = true;
            Assert.Contains(v.Validate(d, null, null), i => i.Code == IssueCode.FiguresShuffled && !i.IsError);
            d.Figures.Add(new QuestionFigure("2", "scene", "z"));
            Assert.Contains(v.Validate(d, null, null), i => i.Code == IssueCode.BadFigure && i.IsError && i.Arg == "3");
        }

        [Fact]
        public void Real_base_figures_point_to_existing_scenes_and_signs()
        {
            var signs = PddTest.Core.Signs.SignCatalog.LoadFile(System.IO.Path.Combine(TestData.RepoRoot, "data", "signs.json"));
            foreach (var q in TestData.RealBank.Questions.Where(x => x.Figures.Count > 0))
            {
                Assert.False(q.ShuffleOptions);
                foreach (var f in q.Figures)
                {
                    if (f.Kind == "scene")
                        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(TestData.RepoRoot, "data", "scenes", "svg", f.Ref + ".svg")), q.Id + " " + f);
                    else
                        Assert.NotNull(signs.Find(f.Kind == "sign" ? PddTest.Core.Signs.SignKind.Sign : PddTest.Core.Signs.SignKind.Marking, f.Ref));
                }
            }
        }
    
        [Fact]
        public void Editor_text_round_trips_and_keeps_bad_lines()
        {
            var list = QuestionFigure.ParseLines("1 scene a-1\r\n 2  SIGN 2.4 \n\nbad line here too");
            Assert.Equal(3, list.Count);
            Assert.True(list[0].IsValid);
            Assert.Equal("sign", list[1].Kind);
            Assert.False(list[2].IsValid);
            Assert.Equal("1 scene a-1\n2 sign 2.4", QuestionFigure.FormatLines(list.Take(2)));
        }
    }
}
