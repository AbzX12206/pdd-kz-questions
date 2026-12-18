using System;
using System.Collections.Generic;
using System.Linq;
using PddTest.Core.Exam;
using PddTest.Core.Questions;
using Xunit;

namespace PddTest.Core.Tests
{
    public class ExamBuilderTests
    {
        [Fact]
        public void Real_base_exam_has_40_unique_ok_questions_with_config_proportions()
        {
            var bank = TestData.RealBank;
            var config = DataConfig.LoadFile(TestData.ConfigPath);
            var totalW = config.TopicWeights.Values.Sum();
            for (int seed = 0; seed < 20; seed++)
            {
                var exam = ExamBuilder.Build(bank.OkQuestions, 40, config.TopicWeights, new Random(seed));
                Assert.Equal(40, exam.Count);
                Assert.Equal(40, exam.Select(q => q.Id).Distinct().Count());
                Assert.All(exam, q => Assert.True(q.IsOk));
                foreach (var g in exam.GroupBy(q => q.Topic))
                {
                    double expected = 40 * config.TopicWeights[g.Key] / totalW;
                    Assert.InRange(g.Count(), Math.Floor(expected), Math.Ceiling(expected));
                }
            }
        }

        [Fact]
        public void Allocation_is_exact_and_capped()
        {
            var available = new Dictionary<string, int> { ["a"] = 100, ["b"] = 2, ["c"] = 100 };
            var weights = new Dictionary<string, double> { ["a"] = 1, ["b"] = 10, ["c"] = 1 };
            var q = ExamBuilder.Allocate(available, 20, weights);
            Assert.Equal(20, q.Values.Sum());
            Assert.Equal(2, q["b"]); // capped at what is available
            Assert.Equal(9, q["a"]);
            Assert.Equal(9, q["c"]);
        }

        [Fact]
        public void Without_config_allocation_follows_topic_size()
        {
            var available = new Dictionary<string, int> { ["big"] = 300, ["small"] = 100 };
            var q = ExamBuilder.Allocate(available, 40, null);
            Assert.Equal(30, q["big"]);
            Assert.Equal(10, q["small"]);
        }

        [Fact]
        public void Topics_missing_from_config_still_get_questions()
        {
            var available = new Dictionary<string, int> { ["known"] = 50, ["new"] = 50 };
            var weights = new Dictionary<string, double> { ["known"] = 10 };
            var q = ExamBuilder.Allocate(available, 10, weights);
            Assert.Equal(10, q.Values.Sum());
            Assert.True(q["new"] > 0);
        }

        [Fact]
        public void Small_pool_returns_everything_once()
        {
            var pool = Enumerable.Range(0, 7).Select(i => TestData.Q("q" + i, topic: "t" + (i % 2))).ToList();
            var exam = ExamBuilder.Build(pool, 40, null, new Random(1));
            Assert.Equal(7, exam.Count);
            Assert.Equal(7, exam.Distinct().Count());
        }

        [Fact]
        public void One_question_base_and_empty_pool()
        {
            Assert.Single(ExamBuilder.Build(new[] { TestData.Q("only") }, 40, null, new Random(1)));
            Assert.Empty(ExamBuilder.Build(Array.Empty<Question>(), 40, null, new Random(1)));
            Assert.Empty(ExamBuilder.Build(new[] { TestData.Q("a") }, 0, null, new Random(1)));
        }
    }
}
