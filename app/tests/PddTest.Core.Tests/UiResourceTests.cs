using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace PddTest.Core.Tests
{
    /// <summary>
    /// Checks of the WPF project that need no Windows: every resource key the XAML and C# use exists,
    /// every XAML file is well-formed, string formats are valid, and theme colours meet WCAG AA.
    /// </summary>
    public class UiResourceTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static string AppDir => Path.Combine(TestData.RepoRoot, "app", "src", "PddTest.App");

        private static IEnumerable<string> Files(string pattern)
            => Directory.EnumerateFiles(AppDir, pattern, SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                         && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));

        private static Dictionary<string, string> Strings()
        {
            var doc = XDocument.Load(Path.Combine(AppDir, "Resources", "Strings.kk.xaml"));
            return doc.Root!.Elements().ToDictionary(e => (string)e.Attribute(X + "Key")!, e => e.Value);
        }

        private static HashSet<string> AllKeys()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in Files("*.xaml"))
                foreach (var e in XDocument.Load(f).Descendants())
                {
                    var k = (string?)e.Attribute(X + "Key");
                    if (k != null) keys.Add(k);
                }
            // Set in code by ThemeService.
            foreach (var k in new[] { "Font.Small", "Font.Body", "Font.Option", "Font.Question", "Font.Subtitle", "Font.Title", "Font.Display" }) keys.Add(k);
            return keys;
        }

        [Fact]
        public void Every_xaml_file_is_well_formed()
        {
            var files = Files("*.xaml").ToList();
            Assert.NotEmpty(files);
            foreach (var f in files) XDocument.Load(f);
        }

        [Fact]
        public void Every_StaticResource_and_DynamicResource_key_exists()
        {
            var keys = AllKeys();
            var re = new Regex(@"\{(?:StaticResource|DynamicResource)\s+([A-Za-z0-9_.]+)\s*\}");
            var missing = new List<string>();
            foreach (var f in Files("*.xaml"))
                foreach (Match m in re.Matches(File.ReadAllText(f)))
                    if (!keys.Contains(m.Groups[1].Value)) missing.Add(Path.GetFileName(f) + ": " + m.Groups[1].Value);
            Assert.True(missing.Count == 0, "Missing resource keys:\n" + string.Join("\n", missing.Distinct()));
        }

        [Fact]
        public void Every_string_key_used_in_code_exists()
        {
            var strings = Strings();
            var re = new Regex("\"(S\\.[A-Za-z0-9.]+)\"");
            var missing = new List<string>();
            foreach (var f in Files("*.cs"))
                foreach (Match m in re.Matches(File.ReadAllText(f)))
                {
                    var key = m.Groups[1].Value;
                    bool ok = key.EndsWith(".", StringComparison.Ordinal)
                        ? strings.Keys.Any(k => k.StartsWith(key, StringComparison.Ordinal))
                        : strings.ContainsKey(key);
                    if (!ok) missing.Add(Path.GetFileName(f) + ": " + key);
                }
            Assert.True(missing.Count == 0, "Missing strings:\n" + string.Join("\n", missing.Distinct()));
        }

        [Fact]
        public void Dynamic_string_keys_cover_every_enum_value()
        {
            var strings = Strings();
            void Check(string prefix, Type enumType, params string[] skip)
            {
                foreach (var name in Enum.GetNames(enumType).Except(skip))
                    Assert.True(strings.ContainsKey(prefix + name), "Missing " + prefix + name);
            }
            Check("S.Readiness.", typeof(Stats.Readiness));
            Check("S.Reject.", typeof(Questions.RejectReason));
            Check("S.Update.Fail.", typeof(Questions.LoadFailure), "None");
            Check("S.Startup.NoQuestions.", typeof(Questions.LoadFailure), "None");
            Check("S.Bulk.Skip.", typeof(Media.BulkSkipReason));
            Check("S.Editor.Issue.", typeof(Editing.IssueCode));
        }

        /// <summary>The «ПДД мәтіні» and «Қате туралы хабарлау» screens have their own Kazakh strings (0.3.0).</summary>
        [Fact]
        public void Reader_and_report_strings_are_present_and_Kazakh()
        {
            var s = Strings();
            var required = new[]
            {
                "S.Nav.PddText", "S.Pdd.Title", "S.Pdd.Toc", "S.Pdd.Search", "S.Pdd.NextHit", "S.Pdd.PrevHit", "S.Pdd.HitCount", "S.Pdd.NoHits",
                "S.Pdd.GoTo", "S.Pdd.GoToNotFound", "S.Pdd.RefNotFound", "S.Pdd.ParentOnly", "S.Pdd.NoRef", "S.Pdd.Bookmarks", "S.Pdd.Bookmark",
                "S.Pdd.RemoveBookmark", "S.Pdd.Related", "S.Pdd.OpenRelated", "S.Pdd.Signs", "S.Pdd.Back", "S.Pdd.OpenRuleTip",
                "S.Report.Button", "S.Report.Title", "S.Report.Open", "S.Report.Copy", "S.Report.Cancel", "S.Report.Copied", "S.Report.NoBrowser",
            };
            foreach (var k in required) Assert.True(s.ContainsKey(k), k + " is missing");
            Assert.Equal("ПДД мәтіні", s["S.Nav.PddText"]);
            Assert.Equal("Қате туралы хабарлау", s["S.Report.Button"]);
            Assert.Equal("Ашу", s["S.Report.Open"]);
            Assert.Equal("Көшіру", s["S.Report.Copy"]);
            Assert.Equal("Бас тарту", s["S.Report.Cancel"]);
            // Text strings are Cyrillic and none of them is left in Russian (no letters ы/э/ъ that Kazakh UI text here never needs).
            foreach (var k in required.Where(k => k != "S.Pdd.HitCount"))
            {
                Assert.Matches("[А-Яа-яӘәҒғҚқҢңӨөҰұҮүІіҺһ]", s[k]);
                Assert.DoesNotMatch("[ЭэЪъ]", s[k]);
            }
            Assert.Contains("GitHub", s["S.Report.QuestionText"]);
        }

        [Fact]
        public void Strings_are_valid_format_strings_and_not_empty()
        {
            var args = Enumerable.Range(0, 10).Select(i => (object)("a" + i)).ToArray();
            foreach (var kv in Strings())
            {
                Assert.False(string.IsNullOrWhiteSpace(kv.Value), kv.Key + " is empty");
                var ex = Record.Exception(() => string.Format(CultureInfo.InvariantCulture, kv.Value, args));
                Assert.True(ex == null, kv.Key + ": " + ex?.Message);
            }
        }

        [Fact]
        public void Topic_keys_never_appear_in_ui_strings()
        {
            var topics = TestData.RealBank.Topics;
            // The file naming hint is the one place where a question id (which starts with the key) is shown on purpose.
            foreach (var kv in Strings().Where(kv => kv.Key != "S.Media.NamingHint"))
                foreach (var t in topics)
                    Assert.False(Regex.IsMatch(kv.Value, @"\b" + Regex.Escape(t) + @"\b"), kv.Key + " shows the topic key " + t);
        }

        [Fact]
        public void Naming_hint_uses_the_real_id_format()
        {
            var hint = Strings()["S.Media.NamingHint"];
            Assert.Contains("obshchie-001.png", hint);
            Assert.Contains("obshchie-001_2.jpg", hint);
            Assert.Contains("sign_3.24.png", hint);
        }

        // ---------- contrast ----------

        public static IEnumerable<object[]> Themes() => new[] { "Light", "Dark", "HighContrast" }.Select(t => new object[] { t });

        [Theory]
        [MemberData(nameof(Themes))]
        public void Theme_text_colours_meet_wcag_aa(string theme)
        {
            var doc = XDocument.Load(Path.Combine(AppDir, "Themes", "Colors." + theme + ".xaml"));
            var c = doc.Root!.Elements().Where(e => e.Name.LocalName == "Color")
                .ToDictionary(e => ((string)e.Attribute(X + "Key")!).Substring("Color.".Length), e => e.Value.Trim());

            // Text on its backgrounds: 4.5:1.
            var text = new (string fg, string bg)[]
            {
                ("Text", "Bg"), ("Text", "Surface"), ("Text", "SurfaceAlt"), ("Text", "AccentSoft"), ("Text", "SuccessSoft"),
                ("Text", "DangerSoft"), ("Text", "FlagSoft"), ("Text", "Hover"),
                ("TextMuted", "Bg"), ("TextMuted", "Surface"), ("TextMuted", "SurfaceAlt"),
                ("Accent", "Surface"), ("Accent", "AccentSoft"), ("Success", "Surface"), ("Success", "SuccessSoft"),
                ("Danger", "Surface"), ("Danger", "DangerSoft"), ("AccentText", "Accent"),
                ("Surface", "Success"), ("Surface", "Danger"), ("Surface", "Text"),
                ("NavText", "NavBg"), ("NavSelectedText", "NavSelected"), ("SignText", "SignBack"),
            };
            var fails = new List<string>();
            foreach (var (fg, bg) in text)
            {
                double r = Contrast(c[fg], c[bg]);
                if (r < 4.5) fails.Add($"{fg} on {bg}: {r:0.00}");
            }
            // Non-text: focus ring, strong borders, flag icon: 3:1.
            foreach (var (fg, bg) in new[] { ("Focus", "Bg"), ("Focus", "Surface"), ("BorderStrong", "Surface"), ("Flag", "Surface"), ("Accent", "Bg") })
            {
                double r = Contrast(c[fg], c[bg]);
                if (r < 3.0) fails.Add($"{fg} on {bg}: {r:0.00} (non-text)");
            }
            Assert.True(fails.Count == 0, theme + ":\n" + string.Join("\n", fails));
        }

        [Theory]
        [MemberData(nameof(Themes))]
        public void Chart_bars_and_scroll_thumb_are_visible(string theme)
        {
            var doc = XDocument.Load(Path.Combine(AppDir, "Themes", "Colors." + theme + ".xaml"));
            var colors = doc.Root!.Elements().Where(e => e.Name.LocalName == "Color")
                .ToDictionary(e => (string)e.Attribute(X + "Key")!, e => e.Value.Trim());
            string BrushColor(string key)
            {
                var b = doc.Root!.Elements().First(e => e.Name.LocalName == "SolidColorBrush" && (string)e.Attribute(X + "Key")! == key);
                var v = (string)b.Attribute("Color")!;
                return v.StartsWith("{") ? colors[v.Trim('{', '}').Split(' ')[1]] : v;
            }
            Assert.True(Contrast(BrushColor("Brush.ChartBar"), colors["Color.Surface"]) >= 3.0, "chart bars");
            // Scroll thumb against the page and card backgrounds.
            Assert.True(Contrast(BrushColor("Brush.ScrollThumb"), colors["Color.Bg"]) >= 3.0, "scroll thumb on Bg");
            Assert.True(Contrast(BrushColor("Brush.ScrollThumb"), colors["Color.Surface"]) >= 3.0, "scroll thumb on Surface");
        }

        [Fact]
        public void Scroll_thumb_has_a_minimum_length_of_32_px()
        {
            var doc = XDocument.Load(Path.Combine(AppDir, "Themes", "Controls.xaml"));
            var values = doc.Descendants().Where(e => e.Name.LocalName == "Double")
                .Where(e => ((string?)e.Attribute(X + "Key") ?? "").Contains("ScrollBarButton"))
                .Select(e => double.Parse(e.Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
            Assert.Equal(2, values.Count);
            // Track takes half of the value as the minimum; the thumb template has a 2 px margin on each side.
            Assert.All(values, v => Assert.True(v / 2 - 4 >= 32, "thumb minimum " + (v / 2 - 4)));
        }

        private static double Contrast(string a, string b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        private static double Luminance(string hex)
        {
            hex = hex.TrimStart('#');
            if (hex.Length == 8) hex = hex.Substring(2); // ARGB: alpha ignored, colours are opaque
            double Ch(int i)
            {
                double v = int.Parse(hex.Substring(i, 2), NumberStyles.HexNumber) / 255.0;
                return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Ch(0) + 0.7152 * Ch(2) + 0.0722 * Ch(4);
        }
    }
}
