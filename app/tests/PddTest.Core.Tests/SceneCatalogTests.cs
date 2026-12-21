using System.IO;
using System.Linq;
using PddTest.Core.Scenes;
using PddTest.Core.Signs;
using Xunit;

namespace PddTest.Core.Tests
{
    public class SceneCatalogTests
    {
        [Fact]
        public void Only_verified_scenes_are_returned()
        {
            var c = SceneCatalog.Parse(@"{""schema_version"":1,""scenes"":[
                {""question"":""perekrestki-040"",""svg"":""scenes/svg/perekrestki-040.svg"",""verified"":true},
                {""question"":""perekrestki-041"",""svg"":""scenes/svg/perekrestki-041.svg"",""verified"":false}]}");
            Assert.Equal(2, c.All.Count);
            Assert.NotNull(c.For("perekrestki-040"));
            Assert.Null(c.For("perekrestki-041"));
            Assert.True(c.HasScene("perekrestki-040"));
            Assert.Equal(new[] { "perekrestki-040" }, c.VerifiedQuestionIds.ToArray());
        }

        [Theory]
        [InlineData("../secret.svg")]
        [InlineData("scenes/svg/other-001.svg")]
        [InlineData("signs/svg/2.4.svg")]
        [InlineData("scenes/svg/../../x.svg")]
        public void A_picture_outside_its_own_file_is_ignored(string svg)
        {
            var c = SceneCatalog.Parse(@"{""scenes"":[{""question"":""perekrestki-040"",""svg"":""" + svg + @""",""verified"":true}]}");
            Assert.Empty(c.All);
        }

        [Fact]
        public void Missing_or_broken_index_gives_an_empty_catalog()
        {
            var dir = TestData.TempDir();
            Assert.Empty(SceneCatalog.LoadFile(Path.Combine(dir, "none.json")).All);
            File.WriteAllText(Path.Combine(dir, "bad.json"), "{");
            Assert.Empty(SceneCatalog.LoadFile(Path.Combine(dir, "bad.json")).All);
        }

        [Fact]
        public void Every_scene_of_the_repository_is_read_by_SvgLite_and_belongs_to_a_question()
        {
            var data = Path.Combine(TestData.RepoRoot, "data");
            var c = SceneCatalog.LoadFile(Path.Combine(data, "scenes", "index.json"));
            Assert.True(c.All.Count >= 12, "prototype scenes are missing");
            foreach (var e in c.All)
            {
                Assert.NotNull(TestData.RealBank.Find(e.QuestionId));
                var doc = SvgLite.Parse(File.ReadAllText(Path.Combine(data, e.Svg.Replace('/', Path.DirectorySeparatorChar))));
                // A road scene is 16:10; a section or panels scene (pictures of road elements) has a fixed height and
                // the width of its strips, so only its ratio range is checked.
                var json = Path.Combine(data, "scenes", Path.GetFileNameWithoutExtension(e.Svg) + ".json");
                if (File.ReadAllText(json).Contains("\"road\""))
                    Assert.Equal(1.6, doc.ViewWidth / doc.ViewHeight, 2);
                else
                    Assert.InRange(doc.ViewWidth / doc.ViewHeight, 0.9, 2.8);
                // A figure of a "which picture" question may be deliberately plain (a straight road without a junction).
                // A close-up of one traffic light is a pole, a housing and its lamps: at least three lamps make it
                // more than 5 shapes.
                var min = File.ReadAllText(json).Contains("\"closeup\"") ? 5 : e.Figure.Length > 0 ? 10 : 20;
                Assert.True(doc.Shapes.Count > min, e.Svg);
            }
        }
    }
}
