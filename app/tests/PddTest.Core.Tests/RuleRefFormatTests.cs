using System.Linq;
using PddTest.Core.Questions;
using Xunit;

namespace PddTest.Core.Tests
{
    public class RuleRefFormatTests
    {
        [Theory]
        [InlineData("п. 48", "48-тармақ")]
        [InlineData("п. 9 8)", "9-тармақ, 8) тармақша")]
        [InlineData("п. 2 52); п. 2 10)", "2-тармақ, 52) тармақша; 2-тармақ, 10) тармақша")]
        [InlineData("1-қосымша, 3.24", "1-қосымша, 3.24")]
        [InlineData("Негізгі ережелер, 9", "Негізгі ережелер, 9")]
        [InlineData("", "")]
        public void Formats_rule_references(string raw, string expected)
            => Assert.Equal(expected, RuleRefFormat.Display(raw));

        [Fact]
        public void No_rule_reference_of_the_base_keeps_the_raw_point_form()
        {
            foreach (var q in TestData.RealBank.Questions)
            {
                var shown = RuleRefFormat.Display(q.RuleRef);
                Assert.DoesNotMatch(@"(^|; )п\. \d+ \d+\)", shown);
                Assert.False(string.IsNullOrWhiteSpace(shown) && !string.IsNullOrWhiteSpace(q.RuleRef), q.Id);
            }
        }
    }
}
