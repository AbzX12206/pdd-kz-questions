using System.IO;
using System.Linq;
using PddTest.Core.Questions;
using Xunit;

namespace PddTest.Core.Tests
{
    public class QuestionLoaderTests
    {
        [Fact]
        public void Real_base_loads_without_rejections()
        {
            var r = TestData.Real;
            Assert.True(r.Success);
            Assert.Empty(r.Rejected);
            Assert.True(r.Bank.Count >= 1);
            Assert.Equal("2026-11-03", r.Bank.PddEdition);
            Assert.All(r.Bank.Questions, q =>
            {
                Assert.InRange(q.Options.Count, 3, 6);
                Assert.InRange(q.Correct, 0, q.Options.Count - 1);
            });
            Assert.True(r.Bank.OkQuestions.Count <= r.Bank.Count);
            Assert.All(r.Bank.OkQuestions, q => Assert.Equal("ok", q.Status));
        }

        [Fact]
        public void Real_base_counts_match_the_file()
        {
            var raw = System.Text.Json.JsonDocument.Parse(File.ReadAllText(TestData.QuestionsPath));
            var arr = raw.RootElement.GetProperty("questions");
            Assert.Equal(arr.GetArrayLength(), TestData.RealBank.Count);
            int ok = arr.EnumerateArray().Count(e => e.GetProperty("status").GetString() == "ok");
            Assert.Equal(ok, TestData.RealBank.OkQuestions.Count);
        }

        [Fact]
        public void Bad_questions_are_rejected_one_by_one()
        {
            const string json = @"{ ""pdd_edition"": ""x"", ""questions"": [
              { ""id"": ""a"", ""question"": ""Q?"", ""options"": [""1"",""2"",""3""], ""correct"": 1, ""status"": ""ok"" },
              { ""id"": ""a"", ""question"": ""Dup?"", ""options"": [""1"",""2"",""3""], ""correct"": 0 },
              { ""question"": ""No id"", ""options"": [""1"",""2"",""3""], ""correct"": 0 },
              { ""id"": ""b"", ""question"": ""Two options"", ""options"": [""1"",""2""], ""correct"": 0 },
              { ""id"": ""c"", ""question"": ""Seven"", ""options"": [""1"",""2"",""3"",""4"",""5"",""6"",""7""], ""correct"": 0 },
              { ""id"": ""d"", ""question"": ""Bad correct"", ""options"": [""1"",""2"",""3""], ""correct"": 3 },
              { ""id"": ""e"", ""question"": """", ""options"": [""1"",""2"",""3""], ""correct"": 0 },
              { ""id"": ""f"", ""question"": ""Empty option"", ""options"": [""1"","" "",""3""], ""correct"": 0 },
              { ""id"": ""g"", ""question"": ""Two correct"", ""options"": [""1"",""2"",""3""], ""correct"": [0,1] },
              42
            ]}";
            var r = QuestionLoader.LoadString(json);
            Assert.True(r.Success);
            Assert.Single(r.Bank.Questions);
            Assert.Equal(9, r.Rejected.Count);
            Assert.Contains(r.Rejected, x => x.Reason == RejectReason.DuplicateId);
            Assert.Contains(r.Rejected, x => x.Reason == RejectReason.MissingId);
            Assert.Equal(2, r.Rejected.Count(x => x.Reason == RejectReason.BadOptionsCount));
            Assert.Equal(2, r.Rejected.Count(x => x.Reason == RejectReason.BadCorrectIndex));
            Assert.Contains(r.Rejected, x => x.Reason == RejectReason.MissingQuestionText);
            Assert.Contains(r.Rejected, x => x.Reason == RejectReason.EmptyOption);
            Assert.Contains(r.Rejected, x => x.Reason == RejectReason.NotAnObject);
        }

        [Fact]
        public void Root_array_and_defaults_are_accepted()
        {
            var r = QuestionLoader.LoadString(@"[{ ""id"": ""x"", ""question"": ""Q?"", ""options"": [""a"",""b"",""c""], ""correct"": 2 }]");
            Assert.True(r.Success);
            var q = r.Bank.Find("x")!;
            Assert.Equal("ok", q.Status);
            Assert.Equal("other", q.Topic);
            Assert.True(q.IsOk);
        }

        [Fact]
        public void Not_json_and_empty_fail_cleanly()
        {
            Assert.Equal(LoadFailure.NotJson, QuestionLoader.LoadString("{ nope").Failure);
            Assert.Equal(LoadFailure.NoQuestionsArray, QuestionLoader.LoadString(@"{""a"":1}").Failure);
            Assert.Equal(LoadFailure.NoValidQuestions, QuestionLoader.LoadString(@"{""questions"":[]}").Failure);
            Assert.Equal(LoadFailure.FileNotFound, QuestionLoader.LoadFile("/nonexistent/q.json").Failure);
        }

        [Fact]
        public void Single_question_base_works()
        {
            var r = QuestionLoader.LoadString(@"{""questions"":[{ ""id"": ""only"", ""question"": ""Q?"", ""options"": [""a"",""b"",""c""], ""correct"": 0 }]}");
            Assert.True(r.Success);
            Assert.Single(r.Bank.OkQuestions);
        }

        [Fact]
        public void Config_is_read_with_markers_and_weights()
        {
            var c = DataConfig.LoadFile(TestData.ConfigPath);
            Assert.True(c.TopicWeights.Count > 0);
            Assert.Contains("барлығы дұрыс", c.PinnedMarkers);
            Assert.Contains("ешқайсысы дұрыс емес", c.PinnedMarkers);
            Assert.Same(DataConfig.Default, DataConfig.LoadFile("/nonexistent/config.json"));
        }

        [Fact]
        public void Search_finds_by_text_rule_and_sign()
        {
            var bank = TestData.RealBank;
            var search = new QuestionSearch(bank);
            var withSign = bank.Questions.First(q => q.SignCodes.Count > 0);
            var bySign = search.Search(withSign.SignCodes[0]);
            Assert.Contains(withSign, bySign);

            var byText = search.Search("жеткіліксіз көріну");
            Assert.NotEmpty(byText);

            var withRule = bank.Questions.First(q => q.RuleRef.StartsWith("п. 73"));
            Assert.Contains(withRule, search.Search("п. 73"));

            var topic = bank.Topics[0];
            Assert.All(search.Search("", topic), q => Assert.Equal(topic, q.Topic));
            Assert.Empty(search.Search(""));
            Assert.Empty(search.Search("zzzzqqqq"));
        }
    }
}
