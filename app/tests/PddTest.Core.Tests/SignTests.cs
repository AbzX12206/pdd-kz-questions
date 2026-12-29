using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using PddTest.Core.Common;
using PddTest.Core.Questions;
using PddTest.Core.Signs;
using PddTest.Core.Srs;
using PddTest.Core.Storage;
using Xunit;

namespace PddTest.Core.Tests
{
    public class SignTests
    {
        private static string SignsPath => Path.Combine(TestData.RepoRoot, "data", "signs.json");
        private static readonly Lazy<SignCatalog> RealLazy = new Lazy<SignCatalog>(() => SignCatalog.LoadFile(SignsPath));
        private static SignCatalog Real => RealLazy.Value;

        /// <summary>5.18.2 and 3.7: names restored from figure 2 of the Kazakh PDF (data/signs_overrides.json, approved 20.12.2026).</summary>
        [Theory]
        [InlineData("5.18.2", "\"Ұсынылатын жылдамдық\" белгісінің әрекеті ету алаңының соңы")]
        [InlineData("3.7", "Тіркемесі бар көлік құралдарының жүруіне тыйым салынады")]
        public void Corrected_sign_names_are_full_and_Kazakh(string code, string expected)
        {
            var r = Real.Find(SignKind.Sign, code);
            Assert.NotNull(r);
            Assert.False(string.IsNullOrWhiteSpace(r!.Name));
            Assert.Equal(expected, r.Name);
            // Not cut: quotes are paired, the name is not another sign's name, the description is not the rest of the name.
            Assert.Equal(0, r.Name.Count(ch => ch == '"') % 2);
            Assert.DoesNotContain(Real.All, o => o.Kind == SignKind.Sign && o.Code != code && o.Name == r.Name);
            Assert.False((r.Description ?? "").StartsWith("белгісінің", StringComparison.Ordinal), r.Description);
            Assert.Matches("[ӘәҒғҚқҢңӨөҰұҮүІіҺһ]", r.Name);
            // The overrides file names the source of every corrected field.
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "data", "signs_overrides.json")));
            var entry = doc.RootElement.GetProperty("overrides").EnumerateArray().Single(o => o.GetProperty("key").GetString() == "sign:" + code);
            Assert.Contains("2-сурет", entry.GetProperty("source").GetString());
            Assert.Equal(expected, entry.GetProperty("fields").GetProperty("name_kk").GetString());
        }

        private static Question Q(string id, string topic, string ruleRef, params string[] signs)
            => new Question(id, topic, "norm", "Сұрақ?", new[] { "a", "b", "c" }, 0, "", ruleRef, 1, signs, true, new[] { "all" }, "ok", false, "2026-11-03");

        private static SignRecord R(string code, string group, string name, bool verified = true, SignKind kind = SignKind.Sign)
            => new SignRecord
            {
                Code = code, Kind = kind, GroupKey = group, GroupName = group, Name = name,
                Svg = "signs/svg/" + code + ".svg", Image = "signs/svg/" + code + ".svg", ImageFormat = "svg", Source = "test", Verified = verified,
            };

        // ---------- signs.json ----------

        [Fact]
        public void Real_signs_json_loads_with_names_and_unique_keys()
        {
            var cat = Real;
            Assert.Equal(342, cat.All.Count);
            Assert.Equal(307, cat.All.Count(r => r.Kind == SignKind.Sign));
            Assert.Equal(35, cat.All.Count(r => r.Kind == SignKind.Marking));
            Assert.All(cat.All, r => Assert.False(string.IsNullOrWhiteSpace(r.Name)));
            Assert.Equal(cat.All.Count, cat.All.Select(r => r.Key).Distinct().Count());
            Assert.Equal(9, cat.Groups.Count);
            Assert.All(cat.All.Where(r => r.Verified), r => Assert.True(r.HasPicture));
            // Every picture named in signs.json exists.
            Assert.All(cat.All.Where(r => r.HasPicture), r => Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "data", r.Image!)), r.Image));
            Assert.All(cat.All.Where(r => r.Svg != null), r => Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "data", r.Svg!)), r.Svg));
        }

        [Fact]
        public void Every_sign_code_of_the_question_bank_has_a_record()
        {
            var cat = Real;
            foreach (var q in TestData.RealBank.Questions)
                foreach (var c in q.SignCodes)
                    Assert.True(cat.Resolve(q, c) != null, q.Id + ": " + c);
        }

        [Fact]
        public void Old_schema_without_pictures_still_loads()
        {
            var json = "{\"signs\":[{\"code\":\"3.24\",\"kind\":\"sign\",\"group\":\"3-тарау. Тыйым салатын белгілер\",\"name_kk\":\"Ең жоғары жылдамдықты шектеу\",\"description_kk\":\"\",\"rule_ref\":\"1-қосымша, 3.24\"}," +
                       "{\"code\":\"1.1\",\"kind\":\"marking\",\"group\":\"1-тарау. Көлденең таңба\",\"name_kk\":null,\"description_kk\":\"x\",\"rule_ref\":\"2-қосымша, 1.1\"}]}";
            var cat = SignCatalog.Parse(json);
            var s = cat.Find(SignKind.Sign, "3.24")!;
            Assert.Equal("sign-3", s.GroupKey);
            Assert.False(s.Verified);
            Assert.False(s.HasPicture);
            Assert.Equal("1-қосымша, 3.24", s.RuleRef);
            var m = cat.Find(SignKind.Marking, "1.1")!;
            Assert.Equal("1.1 таңбасы", m.Name);
            Assert.True(m.NameFromCode);
            Assert.Empty(cat.Usable);
        }

        [Fact]
        public void Verified_without_picture_is_not_usable()
        {
            var cat = SignCatalog.Parse("{\"signs\":[{\"code\":\"2.1\",\"kind\":\"sign\",\"group\":\"2-тарау\",\"name_kk\":\"Басты жол\",\"verified\":true,\"svg\":null}]}");
            Assert.False(cat.All[0].Verified);
            Assert.False(cat.All[0].IsUsable);
        }

        // ---------- sign or marking ----------

        [Fact]
        public void A_code_in_both_appendices_is_resolved_by_rule_ref_then_topic()
        {
            var cat = new SignCatalog(new[]
            {
                R("1.13", "sign-1", "Тік еңіс"),
                R("1.13", "marking-1", "1.13 таңбасы", kind: SignKind.Marking),
                R("1.1", "marking-1", "1.1 таңбасы", kind: SignKind.Marking),
            });
            Assert.Equal(SignKind.Marking, cat.Resolve(Q("a", "perekrestki", "2-қосымша, 1.13"), "1.13")!.Kind);
            Assert.Equal(SignKind.Sign, cat.Resolve(Q("b", "razmetka", "1-қосымша, 1.13"), "1.13")!.Kind);
            Assert.Equal(SignKind.Marking, cat.Resolve(Q("c", "razmetka", "п. 83"), "1.13")!.Kind);
            Assert.Equal(SignKind.Sign, cat.Resolve(Q("d", "obgon", "п. 83"), "1.13")!.Kind);
            // "2-қосымша, 1.1" is not a reference to 1.13
            Assert.Equal(SignKind.Sign, cat.Resolve(Q("e", "obgon", "2-қосымша, 1.1"), "1.13")!.Kind);
            Assert.Null(cat.Resolve(Q("f", "obgon", ""), "9.99"));
        }

        // ---------- picture next to a question ----------

        [Fact]
        public void Only_verified_pictures_are_shown_and_user_media_has_priority()
        {
            var cat = new SignCatalog(new[]
            {
                R("3.24", "sign-3", "Ең жоғары жылдамдықты шектеу"),
                R("3.1", "sign-3", "Кіруге тыйым салынады", verified: false),
            });
            var q = Q("q", "znaki", "1-қосымша, 3.24", "3.24", "3.1", "3.24");
            var shown = cat.PicturesToShow(q, hasUserMedia: false);
            Assert.Single(shown);
            Assert.Equal("3.24", shown[0].Code);
            Assert.Empty(cat.PicturesToShow(q, hasUserMedia: true));

            Assert.False(cat.IsWithoutImage(q, hasUserMedia: false));
            var unverifiedOnly = Q("u", "znaki", "1-қосымша, 3.1", "3.1");
            Assert.True(cat.IsWithoutImage(unverifiedOnly, hasUserMedia: false));
            Assert.False(cat.IsWithoutImage(unverifiedOnly, hasUserMedia: true));
        }

        [Fact]
        public void A_second_picture_of_a_code_is_shown_only_with_the_listed_questions()
        {
            var cat = Real;
            var bank = TestData.RealBank.Questions;
            string Shown(string id) => cat.PicturesForQuestion(bank.Single(q => q.Id == id)).Single(r => r.Code == "5.8.7").Image!;
            var listed = new[] { "raspolozhenie-058", "znaki-109" };
            Assert.All(listed, id => Assert.Equal("signs/official/5.8.7-2.jpg", Shown(id)));
            var others = bank.Where(q => !listed.Contains(q.Id) && cat.PicturesForQuestion(q).Any(r => r.Code == "5.8.7")).ToList();
            Assert.Contains(others, q => q.Id == "raspolozhenie-056");
            Assert.All(others, q => Assert.Equal("signs/official/5.8.7.jpg", Shown(q.Id)));
            // The catalogue keeps the main picture; the variant file exists and has the same code and name.
            var main = cat.Find(SignKind.Sign, "5.8.7")!;
            Assert.Equal("signs/official/5.8.7.jpg", main.Image);
            var v = main.ForPicture("raspolozhenie-058");
            Assert.Equal((main.Key, main.Name, true), (v.Key, v.Name, v.IsUsable));
            Assert.Equal(v.Image, main.ForPicture("znaki-109").Image);
            Assert.True(v.IsRaster);
            Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "data", v.Image!)));
            Assert.Same(main, main.ForPicture("raspolozhenie-056"));
        }

        [Fact]
        public void A_sign_drawn_for_a_question_replaces_the_official_picture_only_there()
        {
            var cat = Real;
            var bank = TestData.RealBank.Questions;
            SignRecord Shown(string id, string code) => cat.PicturesForQuestion(bank.Single(q => q.Id == id)).Single(r => r.Code == code);
            // 3.24 with "80" (the official picture shows "50"); the other questions on 3.24 keep the official picture.
            var v = Shown("skorost-008", "3.24");
            Assert.Equal("signs/drawn/3.24-speed-80.svg", v.Image);
            Assert.Equal("svg", v.ImageFormat);
            Assert.False(v.IsRaster);
            Assert.True(v.IsUsable);
            Assert.Equal("signs/drawn/3.24-speed-80.svg", Shown("skorost-031", "3.24").Image);
            Assert.Equal("signs/drawn/3.24-speed-120.svg", Shown("avtomagistrali-034", "3.24").Image);
            Assert.Equal("signs/official/3.24.jpg", Shown("skorost-049", "3.24").Image);
            Assert.Equal("signs/official/3.24.jpg", cat.Find(SignKind.Sign, "3.24")!.Image);
            foreach (var (id, code) in new[] { ("znaki-037", "3.4"), ("znaki-038", "3.4"), ("znaki-039", "3.4"),
                         ("manevrirovanie-032", "5.8.1"), ("manevrirovanie-066", "5.8.2"), ("znaki-125", "5.21.1"),
                         ("perevozki-057", "1.21"), ("skorost-056", "3.24") })
            {
                var r = Shown(id, code);
                Assert.StartsWith("signs/drawn/" + code + "-", r.Image);
                Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "data", r.Image!)), r.Image);
                Assert.NotNull(SvgLite.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "data", r.Image!))));
            }
            // 1.21 in the sign list and in the other questions stays the warning sign.
            Assert.Equal("signs/official/1.21.jpg", Shown("znaki-014", "1.21").Image);
        }

        // ---------- options ----------

        private static SignCatalog QuizCatalog() => new SignCatalog(new[]
        {
            R("3.1", "sign-3", "Кіруге тыйым салынады"),
            R("3.2", "sign-3", "Жүруге тыйым салынады"),
            R("3.24", "sign-3", "Ең жоғары жылдамдықты шектеу"),
            R("3.27", "sign-3", "Тоқтауға тыйым салынады"),
            R("3.28", "sign-3", "Тоқтап тұруға тыйым салынады"),
            R("3.29", "sign-3", "Айдың тақ күндері тоқтап тұруға тыйым салынады"),
            R("3.30", "sign-3", "Айдың жұп күндері тоқтап тұруға тыйым салынады"),
            R("3.31", "sign-3", "Барлық шектеулер аймағының аяқталуы", verified: false),
            R("1.4.1", "sign-1", "Теміржол өтпесіне жақындау"),
            R("1.4.2", "sign-1", "Теміржол өтпесіне жақындау"),
            R("1.30", "sign-1", "Басқа қауіптер"),
            R("2.1", "sign-2", "Басты жол"),
            R("4.1.1", "sign-4", "Тура жүру"),
            R("1.1", "marking-1", "1.1 таңбасы", kind: SignKind.Marking),
        });

        [Theory]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(6)]
        public void Options_are_from_the_same_group_with_one_right_answer_and_no_repeats(int n)
        {
            var cat = QuizCatalog();
            var answer = cat.Find(SignKind.Sign, "3.24")!;
            for (int seed = 0; seed < 50; seed++)
            {
                var t = SignQuizBuilder.Build(cat, answer, SignTaskType.PictureToName, n, new Random(seed))!;
                Assert.Equal(n, t.Options.Count);
                Assert.Single(t.Options, o => o.Key == answer.Key);
                Assert.Equal(answer, t.Options[t.CorrectIndex]);
                Assert.Equal(t.Options.Count, t.Options.Select(o => o.Key).Distinct().Count());
                Assert.Equal(t.Options.Count, t.Options.Select(o => o.Name).Distinct().Count());
                Assert.All(t.Options, o => Assert.Equal("sign-3", o.GroupKey));
                Assert.All(t.Options, o => Assert.True(o.IsUsable));
            }
        }

        [Fact]
        public void Option_count_is_kept_between_3_and_6_and_limited_by_the_group()
        {
            var cat = QuizCatalog();
            var answer = cat.Find(SignKind.Sign, "3.1")!;
            Assert.Equal(3, SignQuizBuilder.Build(cat, answer, SignTaskType.NameToPicture, 1, new Random(1))!.Options.Count);
            Assert.Equal(6, SignQuizBuilder.Build(cat, answer, SignTaskType.NameToPicture, 10, new Random(1))!.Options.Count);
            // Group 3 has 7 verified signs: 6 distractors are possible, the unverified 3.31 never appears.
            Assert.Equal(6, SignQuizBuilder.Distractors(cat, answer).Count);
            Assert.DoesNotContain(SignQuizBuilder.Distractors(cat, answer), r => r.Code == "3.31");
        }

        [Fact]
        public void Signs_with_too_few_distinct_neighbours_or_unverified_are_not_asked()
        {
            var cat = QuizCatalog();
            // sign-1: 1.4.1 and 1.4.2 share a name, so 1.30 has a single distinct distractor.
            Assert.Null(SignQuizBuilder.Build(cat, cat.Find(SignKind.Sign, "1.30")!, SignTaskType.PictureToName, 4, new Random(1)));
            Assert.Null(SignQuizBuilder.Build(cat, cat.Find(SignKind.Sign, "2.1")!, SignTaskType.PictureToName, 4, new Random(1)));
            Assert.Null(SignQuizBuilder.Build(cat, cat.Find(SignKind.Sign, "3.31")!, SignTaskType.PictureToName, 4, new Random(1)));
            var eligible = SignQuizBuilder.Eligible(cat).Select(r => r.Code).ToList();
            Assert.Equal(new[] { "3.1", "3.2", "3.24", "3.27", "3.28", "3.29", "3.30" }, eligible);
            var session = SignQuizBuilder.BuildSession(cat, null, 4, new Random(3));
            Assert.Equal(7, session.Count);
            Assert.Contains(session, t => t.Type == SignTaskType.NameToPicture);
            Assert.Contains(session, t => t.Type == SignTaskType.PictureToName);
        }

        [Fact]
        public void Real_catalog_offers_no_unverified_sign_in_the_quiz()
        {
            var cat = Real;
            Assert.All(SignQuizBuilder.Eligible(cat), r => Assert.True(r.Verified));
            foreach (var t in SignQuizBuilder.BuildSession(cat, null, 6, new Random(5)))
                Assert.All(t.Options, o => Assert.True(o.Verified));
        }

        [Fact]
        public void Real_catalog_with_verified_signs_feeds_the_quiz_and_the_question_screen()
        {
            var cat = Real;
            Assert.NotEmpty(SignQuizBuilder.Eligible(cat));
            Assert.True(cat.Find(SignKind.Sign, "3.24")!.IsUsable);
            var q = TestData.RealBank.OkQuestions.First(x => x.SignCodes.Contains("3.24"));
            Assert.Contains(cat.PicturesToShow(q, hasUserMedia: false), r => r.Code == "3.24");
            Assert.Empty(cat.PicturesToShow(q, hasUserMedia: true));
        }

        [Fact]
        public void Real_catalog_uses_official_raster_pictures_and_keeps_the_drawn_svg_as_fallback()
        {
            var s = Real.Find(SignKind.Sign, "3.24")!;
            Assert.Equal("signs/official/3.24.jpg", s.Image);
            Assert.Equal("jpeg", s.ImageFormat);
            Assert.True(s.IsRaster);
            Assert.True(s.IsUsable);
            Assert.Equal("signs/svg/3.24.svg", s.Svg);
            Assert.Contains("приложение 1 к ПДД РК", s.Source ?? "");
            var m = Real.Find(SignKind.Marking, "1.1")!;
            Assert.Equal("svg", m.ImageFormat);
            Assert.False(m.IsRaster);
            // doubtful matches stay without an official picture and are not verified
            Assert.False(Real.Find(SignKind.Sign, "5.21.2")!.Verified);
            Assert.All(Real.All.Where(r => r.IsRaster), r => Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "data", r.Image!))));
        }

        [Fact]
        public void Schema_3_image_fields_are_read_and_svg_is_the_fallback()
        {
            var json = "{\"signs\":[" +
                       "{\"code\":\"3.24\",\"kind\":\"sign\",\"group\":\"g\",\"name_kk\":\"a\",\"svg\":\"signs/svg/a.svg\",\"image\":\"signs/official/3.24.jpg\",\"image_format\":\"jpeg\",\"verified\":true}," +
                       "{\"code\":\"3.25\",\"kind\":\"sign\",\"group\":\"g\",\"name_kk\":\"b\",\"svg\":\"signs/svg/b.svg\",\"verified\":true}," +
                       "{\"code\":\"3.26\",\"kind\":\"sign\",\"group\":\"g\",\"name_kk\":\"c\",\"image\":\"signs/official/x.png\",\"verified\":false}]}";
            var cat = SignCatalog.Parse(json);
            var a = cat.Find(SignKind.Sign, "3.24")!;
            Assert.Equal(("signs/official/3.24.jpg", "jpeg", true), (a.Image, a.ImageFormat, a.IsRaster));
            var b = cat.Find(SignKind.Sign, "3.25")!;
            Assert.Equal(("signs/svg/b.svg", "svg", false), (b.Image, b.ImageFormat, b.IsRaster));
            Assert.True(b.IsUsable);
            var c = cat.Find(SignKind.Sign, "3.26")!;
            Assert.Equal("png", c.ImageFormat);
            Assert.False(c.IsUsable);
        }

        /// <summary>Pictures that may legitimately be shared by several codes (none so far).</summary>
        private static readonly HashSet<string> AllowedSharedPictures = new HashSet<string>();

        [Fact]
        public void Random_30_official_mappings_have_the_same_code_and_group_in_the_table_and_the_record()
        {
            using var doc = System.Text.Json.JsonDocument.Parse(
                File.ReadAllText(Path.Combine(TestData.RepoRoot, "data", "signs", "official", "index.json")));
            var images = doc.RootElement.GetProperty("images").EnumerateObject().ToList();
            Assert.True(images.Count >= 290, "official/index.json: " + images.Count);
            int seed = Environment.TickCount;
            var rnd = new Random(seed);
            foreach (var p in images.OrderBy(_ => rnd.Next()).Take(30))
            {
                string code = p.Name, why = $"{code} (seed {seed})";
                var e = p.Value;
                Assert.True(e.GetProperty("kk_code").GetString() == code, why + ": kk_code");
                Assert.True(e.GetProperty("ru_code").GetString() == code, why + ": ru_code");
                Assert.True(e.GetProperty("file").GetString() == $"signs/official/{code}.jpg", why + ": file");
                var r = Real.Find(SignKind.Sign, code);
                Assert.True(r != null, why + ": no record");
                Assert.True(r!.Image == e.GetProperty("file").GetString(), why + ": record uses another picture");
                Assert.True(r.GroupKey == e.GetProperty("group").GetString(), why + $": group {r.GroupKey} / {e.GetProperty("group")}");
                Assert.True(r.GroupKey == "sign-" + code.Split('.')[0], why + ": group of the code");
                Assert.True(r.Verified, why + ": not verified");
            }
            var dup = images.GroupBy(p => p.Value.GetProperty("sha256").GetString()).Where(g => g.Count() > 1)
                .SelectMany(g => g.Select(p => p.Name)).Where(c => !AllowedSharedPictures.Contains(c)).ToList();
            Assert.True(dup.Count == 0, "same picture for several codes: " + string.Join(", ", dup));
            var byFile = Real.All.Where(x => x.IsRaster).GroupBy(x => x.Image).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.True(byFile.Count == 0, "records sharing a picture file: " + string.Join(", ", byFile));
        }

        [Fact]
        public void Doubtful_official_codes_have_no_picture_and_are_not_verified()
        {
            using var doc = System.Text.Json.JsonDocument.Parse(
                File.ReadAllText(Path.Combine(TestData.RepoRoot, "data", "signs", "official", "index.json")));
            foreach (var p in doc.RootElement.GetProperty("doubtful").EnumerateObject())
                foreach (var code in p.Name.Split(new[] { ", " }, StringSplitOptions.None))
                {
                    var r = Real.Find(SignKind.Sign, code);
                    if (r == null) continue; // letter variants that have no record
                    Assert.False(r.IsRaster, code);
                    Assert.False(r.Verified && !r.Image!.StartsWith("signs/svg/"), code);
                }
        }

        // ---------- answers, Leitner, migration ----------

        [Fact]
        public void Sign_answers_use_the_same_leitner_rules_and_are_kept_apart_from_questions()
        {
            using var store = ProgressStore.OpenInMemory();
            var clock = new ManualClock(new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc));
            var cat = QuizCatalog();
            var study = new SignStudyService(() => cat, store, clock, new Random(1));
            var answer = cat.Find(SignKind.Sign, "3.24")!;
            var task = SignQuizBuilder.Build(cat, answer, SignTaskType.PictureToName, 4, new Random(2))!;
            int wrong = Enumerable.Range(0, task.Options.Count).First(i => i != task.CorrectIndex);

            Assert.False(study.Answer(task, wrong));
            var st = store.GetSignState("sign:3.24")!;
            Assert.Equal(1, st.Box);
            Assert.Equal(clock.Today, st.Due);
            Assert.Single(study.DueItems());
            Assert.Empty(store.GetAllStates());
            Assert.Empty(store.GetAnswers());

            Assert.True(study.Answer(task, task.CorrectIndex));
            st = store.GetSignState("sign:3.24")!;
            Assert.Equal(2, st.Box);
            Assert.Equal(clock.Today.AddDays(1), st.Due);
            Assert.Empty(study.DueItems());

            var stats = study.Stats();
            Assert.Equal(2, stats.Answers);
            Assert.Equal(1, stats.Correct);
            Assert.Equal(1, stats.InReview);
            var rows = store.GetSignAnswers();
            Assert.Equal("picture_to_name", rows[0].Task);
            Assert.Equal(task.Options[wrong].Key, rows[0].ChosenKey);
        }

        [Fact]
        public void Migration_3_adds_sign_tables_to_an_existing_database_and_keeps_its_data()
        {
            var dir = TestData.TempDir();
            var path = Path.Combine(dir, "progress.db");
            ProgressStore.InitSqlite();
            using (var c = new SqliteConnection("Data Source=" + path))
            {
                c.Open();
                foreach (var sql in Migrations.All.Take(2))
                {
                    using var cmd = c.CreateCommand();
                    cmd.CommandText = sql;
                    cmd.ExecuteNonQuery();
                }
                using (var cmd = c.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO favorites(question_id, added_at) VALUES('q1', '2026-12-01T00:00:00Z'); PRAGMA user_version = 2;";
                    cmd.ExecuteNonQuery();
                }
            }
            SqliteConnection.ClearAllPools();
            using (var s = ProgressStore.Open(path, null, NullLog.Instance))
            {
                Assert.Equal(3, s.SchemaVersion);
                Assert.True(s.IsFavorite("q1"));
                Assert.Empty(s.GetAllSignStates());
                s.RecordSignAnswer(new SignAnswerRecord { ItemKey = "sign:2.1", Task = "name_to_picture", ChosenKey = "sign:2.1", Correct = false, AnsweredAtUtc = DateTime.UtcNow },
                    Leitner.Apply(null, "sign:2.1", false, DateTime.Today, DateTime.UtcNow));
            }
            SqliteConnection.ClearAllPools();
            using (var s = ProgressStore.Open(path, null, NullLog.Instance))
            {
                Assert.Single(s.GetSignAnswers());
                Assert.Equal(1, s.GetSignState("sign:2.1")!.Box);
            }
        }

        // ---------- SVG ----------

        [Fact]
        public void Every_drawn_svg_parses_with_the_app_reader()
        {
            var files = Directory.GetFiles(Path.Combine(TestData.RepoRoot, "data", "signs", "svg"), "*.svg");
            Assert.NotEmpty(files);
            foreach (var f in files)
            {
                var doc = SvgLite.Parse(File.ReadAllText(f));
                Assert.True(doc.ViewWidth > 0 && doc.ViewHeight > 0, f);
                Assert.NotEmpty(doc.Shapes);
            }
        }

        [Theory]
        [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><script>alert(1)</script></svg>")]
        [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" viewBox=\"0 0 10 10\"><image xlink:href=\"http://example.com/a.png\"/></svg>")]
        [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"1\" height=\"1\" onclick=\"x()\"/></svg>")]
        [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"1\" height=\"1\" fill=\"url(#g)\"/></svg>")]
        [InlineData("<!DOCTYPE svg [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><text>&e;</text></svg>")]
        [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"1\" height=\"1\"/></svg>")]
        [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><path d=\"M0 0 A 5 5 0 0 1 10 10\"/></svg>")]
        public void Unsafe_or_unsupported_svg_is_rejected(string xml)
        {
            Assert.ThrowsAny<Exception>(() => SvgLite.Parse(xml));
        }

        [Fact]
        public void Transforms_compose_like_svg()
        {
            var m = SvgLite.Transform("translate(10 0) rotate(90)");
            var (x, y) = m.Apply(1, 0);
            Assert.Equal(10, x, 6);
            Assert.Equal(1, y, 6);
            var r = SvgLite.Transform("rotate(180 50 50)");
            (x, y) = r.Apply(40, 50);
            Assert.Equal(60, x, 6);
            Assert.Equal(50, y, 6);
        }

        [Fact]
        public void Styles_are_inherited_from_groups()
        {
            var doc = SvgLite.Parse("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><g fill=\"#FF0000\" transform=\"translate(1 2)\"><rect width=\"1\" height=\"1\"/><circle r=\"1\" fill=\"none\" stroke=\"#000000\"/></g></svg>");
            Assert.Equal(0xFFFF0000u, doc.Shapes[0].Fill);
            Assert.Equal((1.0, 2.0), doc.Shapes[0].Transform.Apply(0, 0));
            Assert.Null(doc.Shapes[1].Fill);
            Assert.Equal(0xFF000000u, doc.Shapes[1].Stroke);
        }
    }
}
