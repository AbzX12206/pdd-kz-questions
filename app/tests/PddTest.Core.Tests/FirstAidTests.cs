using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using PddTest.Core.Exam;
using PddTest.Core.Questions;
using Xunit;

namespace PddTest.Core.Tests
{
    /// <summary>The first aid topic (pervaya_pomosch): size, sources of rule_ref, display, exam share.</summary>
    public class FirstAidTests
    {
        private static readonly Lazy<Dictionary<string, string>> Index = new Lazy<Dictionary<string, string>>(BuildIndex);

        /// <summary>Same rules as scripts/common.py build_first_aid_index: "&lt;!-- ref: P --&gt;", "N. …", "M) …".</summary>
        private static Dictionary<string, string> BuildIndex()
        {
            var index = new Dictionary<string, string>(StringComparer.Ordinal);
            var dir = Path.Combine(TestData.RepoRoot, "data", "sources", "first_aid");
            foreach (var file in Directory.GetFiles(dir, "*.md").OrderBy(f => f, StringComparer.Ordinal))
            {
                string? prefix = null, point = null;
                foreach (var line in File.ReadAllLines(file))
                {
                    var r = Regex.Match(line, @"^<!-- ref: (.+?) -->$");
                    if (r.Success) { prefix = r.Groups[1].Value; point = null; continue; }
                    if (prefix == null) continue;
                    var p = Regex.Match(line, @"^(\d+)\. ");
                    if (p.Success) { point = prefix + ", " + p.Groups[1].Value; index[point] = line; continue; }
                    var s = Regex.Match(line, @"^(\d+)\) ");
                    if (s.Success && point != null) index[point + " " + s.Groups[1].Value + ")"] = line;
                }
            }
            return index;
        }

        private static List<Question> FirstAidQuestions => TestData.RealBank.Questions.Where(q => q.Topic == FirstAid.Topic).ToList();

        [Fact]
        public void Topic_has_at_least_the_minimum_of_ok_questions_from_config()
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(TestData.ConfigPath));
            int min = doc.RootElement.GetProperty("topic_min_questions").GetProperty(FirstAid.Topic).GetInt32();
            Assert.True(min >= 80, "minimum in config.json");
            Assert.True(FirstAidQuestions.Count(q => q.IsOk) >= min, FirstAidQuestions.Count(q => q.IsOk).ToString());
        }

        [Fact]
        public void Every_rule_ref_exists_in_the_first_aid_sources_and_names_its_document()
        {
            Assert.True(Index.Value.Count > 150);
            foreach (var q in FirstAidQuestions)
            {
                Assert.True(q.HasExternalSource, q.Id);
                Assert.StartsWith("ҚР ДСМ-", q.SourceDoc);
                foreach (var part in q.RuleRef.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0))
                {
                    Assert.True(Index.Value.ContainsKey(part), q.Id + ": " + part);
                    var number = part.Split(' ')[0].Substring("ДСМ-".Length);
                    Assert.Contains("ДСМ-" + number + "/2020", q.SourceDoc);
                }
            }
        }

        [Fact]
        public void Pdd_questions_have_no_external_source()
        {
            Assert.DoesNotContain(TestData.RealBank.Questions, q => q.Topic != FirstAid.Topic && q.HasExternalSource);
        }

        [Theory]
        [InlineData("ДСМ-269 Стандарт, 7 3)", "ДСМ-269 Стандарт, 7-тармақ, 3) тармақша")]
        [InlineData("ДСМ-269 Стандарт, 8", "ДСМ-269 Стандарт, 8-тармақ")]
        [InlineData("ДСМ-118 Құрамы, 16; ДСМ-118 Құрамы, 17", "ДСМ-118 Құрамы, 16-тармақ; ДСМ-118 Құрамы, 17-тармақ")]
        public void First_aid_rule_ref_is_shown_readably(string raw, string shown)
        {
            Assert.Equal(shown, RuleRefFormat.Display(raw));
            Assert.True(RuleRefFormat.IsExternal(raw));
        }

        [Theory]
        [InlineData("п. 9 8)")]
        [InlineData("п. 2 1); ДСМ-269 Стандарт, 8")]
        [InlineData("")]
        public void Pdd_rule_ref_is_not_external(string raw) => Assert.False(RuleRefFormat.IsExternal(raw));

        [Fact]
        public void Exam_gives_first_aid_about_the_share_of_an_average_topic()
        {
            var weights = DataConfig.LoadFile(TestData.ConfigPath).TopicWeights;
            Assert.True(weights.ContainsKey(FirstAid.Topic));
            var available = TestData.RealBank.OkQuestions.GroupBy(q => q.Topic).ToDictionary(g => g.Key, g => g.Count());
            var alloc = ExamBuilder.Allocate(available, 400, weights);
            double average = 400.0 / available.Count;
            Assert.InRange(alloc[FirstAid.Topic], (int)(average * 0.6), (int)(average * 1.4));
        }

        [Fact]
        public void Source_doc_survives_the_editor_round_trip()
        {
            var q = FirstAidQuestions.First();
            var draft = PddTest.Core.Editing.QuestionDraft.From(q);
            var back = PddTest.Core.Editing.QuestionDraft.FromJson(draft.ToJson("original"))!;
            Assert.Equal(q.SourceDoc, back.SourceDoc);
            Assert.Equal(q.SourceDoc, back.ToQuestion().SourceDoc);
        }
    }
}
