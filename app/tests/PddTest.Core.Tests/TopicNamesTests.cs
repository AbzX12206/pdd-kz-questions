using System.Collections.Generic;
using System.IO;
using System.Linq;
using PddTest.Core.Common;
using PddTest.Core.Questions;
using Xunit;

namespace PddTest.Core.Tests
{
    public class TopicNamesTests
    {
        private static string TopicsPath => Path.Combine(TestData.RepoRoot, "data", "topics_kk.json");

        /// <summary>
        /// Every topic key in questions.json has a non-empty Kazakh name. Fails when a base update brings a topic
        /// without a name: add it to data/topics_kk.json.
        /// </summary>
        /// <summary>Every topic has a short name for menus and charts (at most 32 characters, Kazakh text).</summary>
        [Fact]
        public void Every_topic_has_a_short_name_that_fits_menus()
        {
            var names = TopicNames.LoadFile(TopicsPath);
            foreach (var t in TestData.RealBank.Topics)
            {
                var s = names.DisplayShort(t, TestData.RealBank, "Тақырып {0}");
                Assert.True(names.ShortNames.ContainsKey(t), "No short name for " + t);
                Assert.InRange(s.Length, 3, 32);
                Assert.DoesNotContain(s, c => c >= 'a' && c <= 'z');
            }
        }

        [Fact]
        public void Every_topic_of_the_base_has_a_kazakh_name()
        {
            var names = TopicNames.LoadFile(TopicsPath);
            var missing = names.Missing(TestData.RealBank);
            Assert.True(missing.Count == 0, "Topics without a Kazakh name in data/topics_kk.json: " + string.Join(", ", missing));
            foreach (var t in TestData.RealBank.Topics)
            {
                var n = names.TryGet(t)!;
                Assert.False(string.IsNullOrWhiteSpace(n));
                Assert.NotEqual(t, n);
                // A name must be Kazakh text, not a Latin key.
                Assert.DoesNotContain(n, c => c >= 'a' && c <= 'z');
            }
        }

        [Fact]
        public void No_extra_names_for_topics_the_base_does_not_have()
        {
            var names = TopicNames.LoadFile(TopicsPath);
            var topics = new HashSet<string>(TestData.RealBank.Topics);
            Assert.All(names.Names.Keys, k => Assert.Contains(k, topics));
        }

        [Fact]
        public void Unknown_topic_is_shown_as_numbered_topic_and_logged_once()
        {
            var log = new ListLog();
            var names = new TopicNames(new Dictionary<string, string> { ["a"] = "Бірінші" }, log);
            var bank = TestData.Bank(TestData.Q("1", topic: "a"), TestData.Q("2", topic: "new_topic"));
            Assert.Equal("Бірінші", names.Display("a", bank, "Тақырып {0}"));
            Assert.Equal("Тақырып 2", names.Display("new_topic", bank, "Тақырып {0}"));
            Assert.Equal("Тақырып 2", names.Display("new_topic", bank, "Тақырып {0}"));
            Assert.Single(log.Warnings);
            Assert.Equal(new[] { "new_topic" }, names.Missing(bank));
        }

        [Fact]
        public void Missing_file_gives_empty_names_without_crash()
        {
            var names = TopicNames.LoadFile("/nonexistent/topics_kk.json");
            Assert.Empty(names.Names);
            Assert.Equal("Тақырып 1", names.Display(TestData.RealBank.Topics[0], TestData.RealBank, "Тақырып {0}"));
        }

        private sealed class ListLog : ILog
        {
            public List<string> Warnings { get; } = new List<string>();
            public void Info(string message) { }
            public void Warn(string message) => Warnings.Add(message);
            public void Error(string message, System.Exception? ex = null) { }
        }
    }
}
