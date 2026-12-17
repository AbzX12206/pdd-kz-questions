using System;
using System.Linq;
using PddTest.Core.Options;
using PddTest.Core.Questions;
using Xunit;

namespace PddTest.Core.Tests
{
    public class OptionShufflerTests
    {
        private static OptionShuffler RealShuffler() => new OptionShuffler(DataConfig.LoadFile(TestData.ConfigPath).PinnedMarkers);

        [Theory]
        [InlineData("Барлығы дұрыс", true)]
        [InlineData("барлығы дұрыс.", true)]
        [InlineData("«Барлығы дұрыс»", true)]
        [InlineData("Жоғарыда аталғандардың барлығы", true)]
        [InlineData("Жоғарыда аталғандардың барлығына", true)]
        [InlineData("Жоғарыдағылардың бәрі", true)]
        [InlineData("Ешқайсысы дұрыс емес", true)]
        [InlineData("Дұрыс жауап жоқ", true)]
        [InlineData("Иә, сигнал берген жүргізушіге барлығы жол беруі тиіс", false)]
        [InlineData("Ешқайсысында қосылмайды", false)]
        [InlineData("300 метрден кем", false)]
        public void Detects_pinned_options(string option, bool pinned)
            => Assert.Equal(pinned, RealShuffler().IsPinned(option));

        /// <summary>Acceptance test over the whole base: the correct answer survives every shuffle and pinned options stay last.</summary>
        [Fact]
        public void Whole_base_keeps_correct_answer_and_pinned_last()
        {
            var shuffler = RealShuffler();
            var bank = TestData.RealBank;
            int pinnedQuestions = 0;
            foreach (var q in bank.Questions)
            {
                var pinned = Enumerable.Range(0, q.Options.Count).Where(i => shuffler.IsPinned(q.Options[i])).ToList();
                if (pinned.Count > 0) pinnedQuestions++;
                for (int seed = 0; seed < 25; seed++)
                {
                    var order = shuffler.Shuffle(q, new Random(seed * 7919 + q.Id.GetHashCode()));
                    // A permutation of all options.
                    Assert.Equal(Enumerable.Range(0, q.Options.Count), order.Order.OrderBy(i => i));
                    // The correct option is the one from the data.
                    Assert.Equal(q.Options[q.Correct], q.Options[order.Order[order.CorrectDisplay]]);
                    Assert.Equal(q.Correct, order.ToOriginal(order.CorrectDisplay));
                    // Pinned options are the last ones, in their original order.
                    var tail = order.Order.Skip(q.Options.Count - pinned.Count).ToList();
                    Assert.Equal(pinned, tail);
                }
            }
            Assert.True(pinnedQuestions > 0, "the real base has 'барлығы дұрыс' style options");
        }

        /// <summary>
        /// The "all/none of the above" options actually present in the base (checked by hand while building the
        /// marker list). If a base update adds a new wording, this test shows it so the marker list can be extended.
        /// </summary>
        [Fact]
        public void Markers_cover_exactly_the_meta_options_found_in_the_base()
        {
            var shuffler = RealShuffler();
            var pinned = TestData.RealBank.Questions
                .SelectMany(q => q.Options.Select((o, i) => (q, o, i)))
                .Where(x => shuffler.IsPinned(x.o))
                .ToList();
            var wordings = pinned.Select(x => x.o).Distinct().OrderBy(x => x).ToList();
            Assert.Equal(new[]
            {
                "Барлығы дұрыс",
                "Жоғарыда аталғандардың барлығы",
                "Жоғарыда аталғандардың барлығын",
                "Жоғарыда аталғандардың барлығына",
                "Жоғарыда аталғандардың барлығында",
            }.OrderBy(x => x), wordings);
            // In the source data they are already the last option.
            Assert.All(pinned, x => Assert.Equal(x.q.Options.Count - 1, x.i));
        }

        [Fact]
        public void User_edited_markers_from_settings_are_used()
        {
            var q = TestData.Q("x", texts: new[] { "Бәрі де мүмкін", "А", "Б" }, correct: 0);
            var custom = new OptionShuffler(new[] { "бәрі де" });
            for (int seed = 0; seed < 20; seed++)
            {
                var o = custom.Shuffle(q, new Random(seed));
                Assert.Equal(0, o.Order.Last());
                Assert.Equal(2, o.CorrectDisplay);
            }
        }

        [Fact]
        public void Shuffling_actually_changes_order()
        {
            var q = TestData.Q("x", options: 6);
            var shuffler = new OptionShuffler(DataConfig.DefaultPinnedMarkers);
            var rng = new Random(1);
            var distinct = Enumerable.Range(0, 30).Select(_ => string.Join(",", shuffler.Shuffle(q, rng).Order)).Distinct().Count();
            Assert.True(distinct > 5);
        }

        [Fact]
        public void No_shuffle_keeps_identity()
        {
            var q = TestData.Q("x", options: 5, correct: 3);
            var o = new OptionShuffler(DataConfig.DefaultPinnedMarkers).Shuffle(q, new Random(3), shuffle: false);
            Assert.Equal(new[] { 0, 1, 2, 3, 4 }, o.Order);
            Assert.Equal(3, o.CorrectDisplay);
        }

        [Fact]
        public void Pinned_option_in_the_middle_moves_last()
        {
            var q = TestData.Q("x", texts: new[] { "А", "Барлығы дұрыс", "Б", "В" }, correct: 1);
            var o = new OptionShuffler(DataConfig.DefaultPinnedMarkers).Shuffle(q, new Random(5));
            Assert.Equal(1, o.Order.Last());
            Assert.Equal(3, o.CorrectDisplay);
        }

        [Fact]
        public void Restore_rejects_bad_orders()
        {
            var q = TestData.Q("x", options: 4, correct: 2);
            var s = new OptionShuffler(DataConfig.DefaultPinnedMarkers);
            Assert.Equal(new[] { 3, 2, 1, 0 }, s.Restore(q, new[] { 3, 2, 1, 0 }).Order);
            Assert.Equal(new[] { 0, 1, 2, 3 }, s.Restore(q, new[] { 0, 0, 1, 2 }).Order);
            Assert.Equal(new[] { 0, 1, 2, 3 }, s.Restore(q, new[] { 0, 1, 2 }).Order);
            Assert.Equal(new[] { 0, 1, 2, 3 }, s.Restore(q, null).Order);
        }
    }
}
