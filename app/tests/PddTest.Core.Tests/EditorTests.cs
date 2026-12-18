using System;
using System.IO;
using System.Linq;
using PddTest.Core.Common;
using PddTest.Core.Editing;
using PddTest.Core.Options;
using PddTest.Core.Questions;
using PddTest.Core.Storage;
using Xunit;

namespace PddTest.Core.Tests
{
    public class EditorTests : IDisposable
    {
        private readonly string _dir = TestData.TempDir();
        private readonly ProgressStore _store = ProgressStore.OpenInMemory();
        private readonly ManualClock _clock = new ManualClock(new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc));
        private readonly QuestionEditService _svc;
        private readonly QuestionValidator _validator = new QuestionValidator(new OptionShuffler(DataConfig.DefaultPinnedMarkers), PddText.Empty);

        public EditorTests()
        {
            _svc = new QuestionEditService(_store, Path.Combine(_dir, "user_questions.json"), _clock, NullLog.Instance);
        }

        public void Dispose()
        {
            _store.Dispose();
            try { Directory.Delete(_dir, true); } catch (IOException) { }
        }

        private static QuestionBank Source() => TestData.Bank(
            TestData.Q("a-001"), TestData.Q("a-002", correct: 1), TestData.Q("b-001", topic: "t2"));

        private static QuestionDraft Own(string text = "Менің сұрағым қандай?")
            => new QuestionDraft { Topic = "t1", Text = text, Options = { "Бірінші", "Екінші", "Үшінші" }, Correct = 1, RuleRef = "п. 1" };

        // ---------- merge ----------

        [Fact]
        public void Merge_applies_overrides_adds_own_and_removes_hidden()
        {
            var src = Source();
            var m = _svc.Merge(src);
            var d = QuestionDraft.From(src.Find("a-001")!);
            d.Text = "Өзгертілген мәтін?";
            Assert.Equal(EditKind.Modified, _svc.Save(d, m));
            m = _svc.Merge(src);
            var own = Own();
            Assert.Equal(EditKind.Own, _svc.Save(own, m));
            Assert.Equal("user-0001", own.Id);
            m = _svc.Merge(src);
            _svc.SetHidden("b-001", true);
            m = _svc.Merge(src);

            Assert.Equal(new[] { "a-001", "a-002", "user-0001" }, m.Bank.Questions.Select(q => q.Id));
            Assert.Equal(4, m.All.Count);
            Assert.Equal("Өзгертілген мәтін?", m.Bank.Find("a-001")!.Text);
            Assert.Equal(EditKind.Modified, m.KindOf("a-001"));
            Assert.Equal(EditKind.Own, m.KindOf("user-0001"));
            Assert.Equal(EditKind.None, m.KindOf("a-002"));
            Assert.True(m.IsHidden("b-001"));
            Assert.False(m.Bank.Contains("b-001"));
            // The source bank itself is never changed.
            Assert.Equal("Сұрақ a-001?", src.Find("a-001")!.Text);
            Assert.Equal("Сұрақ a-001?", m.Source.Find("a-001")!.Text);
            Assert.Empty(m.Conflicts);
        }

        [Fact]
        public void Hidden_own_questions_are_left_out_too()
        {
            var src = Source();
            var own = Own();
            _svc.Save(own, _svc.Merge(src));
            _svc.SetHidden(own.Id, true);
            var m = _svc.Merge(src);
            Assert.False(m.Bank.Contains(own.Id));
            Assert.True(m.All.Contains(own.Id));
            _svc.SetHidden(own.Id, false);
            Assert.True(_svc.Merge(src).Bank.Contains(own.Id));
        }

        [Fact]
        public void Edit_resets_native_reviewed_and_keeps_status()
        {
            var q = new Question("a-001", "t1", "norm", "Сұрақ?", new[] { "1", "2", "3" }, 0, "", "п. 1", 1, Array.Empty<string>(), false,
                new[] { "all" }, "needs_review", true, "2026-11-03");
            var src = TestData.Bank(q);
            var d = QuestionDraft.From(q);
            d.Explanation = "Жаңа түсініктеме.";
            _svc.Save(d, _svc.Merge(src));
            var merged = _svc.Merge(src).Bank.Find("a-001")!;
            Assert.False(merged.NativeReviewed);
            Assert.Equal("needs_review", merged.Status);
        }

        [Fact]
        public void Revert_brings_back_the_source_version()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("a-002")!);
            d.Options[0] = "Басқа нұсқа";
            _svc.Save(d, _svc.Merge(src));
            Assert.Equal(EditKind.Modified, _svc.Merge(src).KindOf("a-002"));
            _svc.Revert("a-002");
            var m = _svc.Merge(src);
            Assert.Equal(EditKind.None, m.KindOf("a-002"));
            Assert.Equal("Нұсқа 0", m.Bank.Find("a-002")!.Options[0]);
        }

        [Fact]
        public void Saving_the_original_content_removes_the_override()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("a-001")!);
            d.Text = "Басқа?";
            _svc.Save(d, _svc.Merge(src));
            d.Text = src.Find("a-001")!.Text;
            Assert.Equal(EditKind.None, _svc.Save(d, _svc.Merge(src)));
            Assert.Empty(_svc.Merge(src).Edits);
        }

        [Fact]
        public void Only_own_questions_can_be_deleted_and_ids_are_not_reused()
        {
            var src = Source();
            var own = Own();
            _svc.Save(own, _svc.Merge(src));
            var m = _svc.Merge(src);
            Assert.False(_svc.Delete("a-001", m));
            Assert.True(_svc.Delete(own.Id, m));
            m = _svc.Merge(src);
            Assert.False(m.All.Contains(own.Id));
            Assert.Equal("user-0002", _svc.NextOwnId(m));
        }

        [Fact]
        public void Override_of_a_removed_id_is_archived_and_not_used()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("b-001")!);
            d.Text = "Өзгерді?";
            _svc.Save(d, _svc.Merge(src));
            var newSource = TestData.Bank(TestData.Q("a-001"), TestData.Q("a-002", correct: 1));
            var m = _svc.Merge(newSource);
            Assert.False(m.Bank.Contains("b-001"));
            Assert.Single(m.Archived);
            Assert.Equal("b-001", m.Archived[0].Id);
            // Back in a later base: the edit applies again.
            Assert.True(_svc.Merge(src).Bank.Find("b-001")!.Text == "Өзгерді?");
        }

        // ---------- conflicts on base update ----------

        [Fact]
        public void Changed_source_question_gives_a_conflict_and_the_edit_wins_until_resolved()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("a-001")!);
            d.Text = "Менің нұсқам?";
            _svc.Save(d, _svc.Merge(src));

            var updated = new Question("a-001", "t1", "norm", "Жаңа ресми мәтін?", new[] { "Нұсқа 0", "Нұсқа 1", "Нұсқа 2", "Нұсқа 3" }, 0,
                "Түсініктеме", "п. 1", 1, Array.Empty<string>(), false, new[] { "all" }, "ok", false, "2026-12-01");
            var newSrc = TestData.Bank(updated, TestData.Q("a-002", correct: 1), TestData.Q("b-001", topic: "t2"));
            var m = _svc.Merge(newSrc);
            var c = Assert.Single(m.Conflicts);
            Assert.Equal("Менің нұсқам?", m.Bank.Find("a-001")!.Text);
            Assert.Equal("Жаңа ресми мәтін?", c.NewBase.Text);
            Assert.Equal("Сұрақ a-001?", c.Edit.BaseDraft!.Text); // for "compare side by side"

            // Saving again keeps the conflict pending.
            var again = QuestionDraft.From(m.Bank.Find("a-001")!);
            again.Explanation = "Тағы өзгерді.";
            _svc.Save(again, m);
            Assert.Single(_svc.Merge(newSrc).Conflicts);

            _svc.ResolveConflict(_svc.Merge(newSrc).Conflicts[0], keepMine: true);
            m = _svc.Merge(newSrc);
            Assert.Empty(m.Conflicts);
            Assert.Equal("Менің нұсқам?", m.Bank.Find("a-001")!.Text);
        }

        [Fact]
        public void Taking_the_new_version_removes_the_edit()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("a-001")!);
            d.Text = "Менің нұсқам?";
            _svc.Save(d, _svc.Merge(src));
            var newSrc = TestData.Bank(new Question("a-001", "t1", "norm", "Жаңа?", new[] { "1", "2", "3" }, 2, "", "п. 1", 1,
                Array.Empty<string>(), false, new[] { "all" }, "ok", false, ""));
            _svc.ResolveConflict(_svc.Merge(newSrc).Conflicts.Single(), keepMine: false);
            var m = _svc.Merge(newSrc);
            Assert.Empty(m.Conflicts);
            Assert.Equal("Жаңа?", m.Bank.Find("a-001")!.Text);
            Assert.Equal(EditKind.None, m.KindOf("a-001"));
        }

        // ---------- history and backup ----------

        [Fact]
        public void History_keeps_the_last_ten_versions_with_time_only()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("a-001")!);
            for (int i = 0; i < 13; i++)
            {
                _clock.Advance(TimeSpan.FromMinutes(1));
                d.Text = "Нұсқа " + i + "?";
                _svc.Save(d, _svc.Merge(src));
            }
            var h = _svc.History("a-001");
            Assert.Equal(ProgressStore.HistoryLimit, h.Count);
            Assert.Equal("Нұсқа 12?", h[0].Draft!.Text);
            Assert.Equal("Нұсқа 3?", h[9].Draft!.Text);
            Assert.True(h[0].SavedUtc > h[9].SavedUtc);
        }

        [Fact]
        public void Edits_come_back_from_user_questions_json_when_the_database_is_new()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("a-001")!);
            d.Text = "Сақталған?";
            _svc.Save(d, _svc.Merge(src));
            _svc.Save(Own(), _svc.Merge(src));
            _svc.SetHidden("b-001", true);
            Assert.True(File.Exists(_svc.BackupPath));

            using var fresh = ProgressStore.OpenInMemory();
            var svc2 = new QuestionEditService(fresh, _svc.BackupPath, _clock, NullLog.Instance);
            var m = svc2.Merge(src);
            Assert.Equal("Сақталған?", m.Bank.Find("a-001")!.Text);
            Assert.True(m.Bank.Contains("user-0001"));
            Assert.True(m.IsHidden("b-001"));
            Assert.Equal("user-0002", svc2.NextOwnId(m));
        }

        // ---------- export / import ----------

        [Fact]
        public void Export_is_a_questions_json_file_that_the_loader_accepts()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("a-002")!);
            d.Text = "Экспортқа?";
            _svc.Save(d, _svc.Merge(src));
            _svc.Save(Own(), _svc.Merge(src));
            _svc.SetHidden("b-001", true);
            var json = _svc.Export(_svc.Merge(src));

            var loaded = QuestionLoader.LoadString(json);
            Assert.True(loaded.Success);
            Assert.Empty(loaded.Rejected);
            Assert.Equal(new[] { "a-002", "user-0001" }, loaded.Bank.Questions.Select(q => q.Id));
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var first = doc.RootElement.GetProperty("questions")[0];
            foreach (var field in new[] { "id", "topic", "qtype", "question", "options", "correct", "explanation", "rule_ref", "difficulty",
                "sign_codes", "needs_image", "applies_to", "lang", "origin", "pdd_edition", "status", "native_reviewed" })
                Assert.True(first.TryGetProperty(field, out _), field);
            Assert.Equal("original", first.GetProperty("origin").GetString());
            Assert.Equal("user", doc.RootElement.GetProperty("questions")[1].GetProperty("origin").GetString());
            Assert.Equal("b-001", doc.RootElement.GetProperty("hidden_ids")[0].GetString());
            Assert.Contains("Экспортқа?", json); // Kazakh text is not escaped
        }

        [Fact]
        public void Export_then_import_into_a_clean_profile_gives_the_same_questions()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("a-002")!);
            d.Text = "Импорт?";
            _svc.Save(d, _svc.Merge(src));
            _svc.Save(Own(), _svc.Merge(src));
            _svc.SetHidden("b-001", true);
            var before = _svc.Merge(src);
            var json = _svc.Export(before);

            using var other = ProgressStore.OpenInMemory();
            var svc2 = new QuestionEditService(other, Path.Combine(_dir, "other.json"), _clock, NullLog.Instance);
            var m = svc2.Merge(src);
            var preview = svc2.PreviewImport(json, m, _validator);
            Assert.True(preview.CanApply);
            Assert.Equal(1, preview.Count(ImportAction.Override));
            Assert.Equal(1, preview.Count(ImportAction.AddOwn));
            Assert.Equal(new[] { "b-001" }, preview.Hide);
            Assert.Equal(2, svc2.ApplyImport(preview, m));

            var after = svc2.Merge(src);
            Assert.Equal(before.Bank.Questions.Select(q => q.Id + q.Text), after.Bank.Questions.Select(q => q.Id + q.Text));
            // Importing the same file again changes nothing.
            var again = svc2.PreviewImport(json, after, _validator);
            Assert.Equal(2, again.Count(ImportAction.Unchanged));
            Assert.False(again.CanApply);
        }

        [Fact]
        public void Import_rejects_invalid_questions_and_renumbers_foreign_ids()
        {
            var src = Source();
            _svc.Save(Own(), _svc.Merge(src)); // user-0001 exists here
            var json = @"{""questions"":[
 {""id"":""user-0001"",""topic"":""t1"",""question"":""Басқа біреудің сұрағы?"",""options"":[""а"",""ә"",""б""],""correct"":0},
 {""id"":""x-777"",""topic"":""t1"",""question"":""Бөтен id?"",""options"":[""а"",""ә"",""б""],""correct"":2},
 {""id"":""bad-1"",""topic"":"""",""question"":""Тақырыпсыз?"",""options"":[""а"",""а"",""б""],""correct"":0},
 {""id"":""bad-2"",""topic"":""t1"",""question"":""Екі нұсқа?"",""options"":[""а"",""ә""],""correct"":0}
]}";
            var m = _svc.Merge(src);
            var p = _svc.PreviewImport(json, m, _validator);
            Assert.Equal(ImportAction.UpdateOwn, p.Items[0].Action);
            Assert.Equal(ImportAction.AddOwn, p.Items[1].Action);
            Assert.Equal("user-0002", p.Items[1].TargetId);
            Assert.Equal(ImportAction.Rejected, p.Items[2].Action);
            Assert.Contains(p.Items[2].Issues, i => i.Code == IssueCode.EmptyTopic);
            Assert.Contains(p.Items[2].Issues, i => i.Code == IssueCode.DuplicateOption);
            Assert.Contains(p.Items[3].Issues, i => i.Code == IssueCode.TooFewOptions);
            Assert.NotEqual("", _svc.PreviewImport("{not json", m, _validator).Failure);
        }

        // ---------- validation ----------

        [Fact]
        public void Validation_errors_block_and_warnings_do_not()
        {
            var d = new QuestionDraft { Topic = "", Text = " ", Options = { "А", "", "а" }, Correct = -1, Difficulty = 4 };
            var issues = _validator.Validate(d, null, null);
            var codes = issues.Where(i => i.IsError).Select(i => i.Code).ToList();
            Assert.Contains(IssueCode.EmptyTopic, codes);
            Assert.Contains(IssueCode.EmptyText, codes);
            Assert.Contains(IssueCode.EmptyOption, codes);
            Assert.Contains(IssueCode.DuplicateOption, codes);
            Assert.Contains(IssueCode.NoCorrect, codes);
            Assert.Contains(IssueCode.BadDifficulty, codes);
            Assert.Contains(issues, i => i.Code == IssueCode.RuleRefMissing && !i.IsError);

            var ok = Own();
            Assert.False(QuestionValidator.HasErrors(_validator.Validate(ok, null, null)));
            ok.Options = Enumerable.Range(1, 7).Select(i => "Нұсқа " + i).ToList();
            Assert.Contains(_validator.Validate(ok, null, null), i => i.Code == IssueCode.TooManyOptions && i.IsError);
        }

        [Fact]
        public void All_correct_option_must_stay_last_and_rule_ref_removal_is_a_warning()
        {
            var d = Own();
            d.Options = new System.Collections.Generic.List<string> { "Бірінші", "Барлығы дұрыс", "Үшінші" };
            var issues = _validator.Validate(d, null, null);
            var pin = Assert.Single(issues, i => i.Code == IssueCode.PinnedNotLast);
            Assert.Equal(1, pin.Option);
            Assert.False(pin.IsError);

            var original = TestData.Q("a-001");
            var edited = QuestionDraft.From(original);
            edited.RuleRef = "";
            Assert.Contains(_validator.Validate(edited, original, null), i => i.Code == IssueCode.RuleRefRemoved && !i.IsError);
        }

        [Fact]
        public void Shuffle_keeps_the_users_own_all_correct_option_last()
        {
            var d = Own();
            d.Options = new System.Collections.Generic.List<string> { "Бір", "Екі", "Үш", "Төрт", "Жоғарыда аталғандардың барлығы" };
            d.Correct = 4;
            var q = d.ToQuestion();
            var shuffler = new OptionShuffler(DataConfig.DefaultPinnedMarkers);
            var rng = new Random(5);
            for (int i = 0; i < 50; i++)
            {
                var order = shuffler.Shuffle(q, rng);
                Assert.Equal(4, order.Order[4]);
                Assert.Equal(4, order.CorrectDisplay);
            }
        }

        [Fact]
        public void Similar_question_warning_names_the_other_question()
        {
            var bank = TestData.RealBank;
            var original = bank.Questions[10];
            var copy = QuestionDraft.From(original);
            copy.Id = "";
            copy.Text = original.Text + " ";
            var issue = Assert.Single(_validator.Validate(copy, null, bank.Questions), i => i.Code == IssueCode.SimilarQuestion);
            Assert.Equal(original.Id, issue.Arg);
            Assert.True(issue.Score >= 0.85);
            Assert.False(issue.IsError);
        }

        [Theory]
        [InlineData("obshchie-001", "obshchie-002", 0.679612)]
        [InlineData("obgon-001", "obgon-002", 0.360947)]
        [InlineData("znaki-010", "znaki-011", 0.466667)]
        [InlineData("svetofor-048", "svetofor-044", 0.839506)]
        public void Similarity_matches_python_difflib(string a, string b, double expected)
        {
            var qa = TestData.RealBank.Find(a)!;
            var qb = TestData.RealBank.Find(b)!;
            var x = TextSimilarity.KeyText(qa.Text, qa.Options, qa.Correct);
            var y = TextSimilarity.KeyText(qb.Text, qb.Options, qb.Correct);
            string longer = x.Length >= y.Length ? x : y, shorter = ReferenceEquals(longer, x) ? y : x;
            Assert.Equal(expected, TextSimilarity.Ratio(longer, shorter), 5);
        }

        [Fact]
        public void Search_finds_the_edited_text()
        {
            var src = Source();
            var d = QuestionDraft.From(src.Find("b-001")!);
            d.Text = "Қарлы жолдағы тежелу жолы?";
            _svc.Save(d, _svc.Merge(src));
            var search = new QuestionSearch(_svc.Merge(src).Bank);
            Assert.Equal("b-001", Assert.Single(search.Search("тежелу")).Id);
            Assert.Empty(search.Search("Сұрақ b-001"));
        }

        // ---------- PDD text ----------

        [Fact]
        public void Every_rule_ref_of_the_base_is_found_in_the_official_text()
        {
            var text = PddText.Load(Path.Combine(TestData.RepoRoot, "data", "sources", "pdd_text_kk.md"));
            Assert.True(text.Count > 500);
            var missing = TestData.RealBank.Questions.SelectMany(q => text.Unknown(q.RuleRef).Select(r => q.Id + ": " + r)).ToList();
            Assert.True(missing.Count == 0, string.Join("\n", missing.Take(20)));
            var withRef = TestData.RealBank.Questions.First(q => q.RuleRef.Length > 0);
            Assert.False(string.IsNullOrWhiteSpace(text.Fragment(withRef.RuleRef)));
        }

        [Fact]
        public void Fragment_of_a_point_and_of_a_subpoint()
        {
            var text = PddText.Parse("# Жол жүрісі қағидалары\n\n## 1-тарау. Жалпы\n\n1. Бірінші тармақ.\n\n> Ескерту. Өзгеріс.\n\n2. Екінші тармақ:\n1) бірінші тармақша;\n2) екінші тармақша.\n\n3. Үшінші.\n");
            Assert.Equal("1. Бірінші тармақ.", text.Fragment("п. 1"));
            Assert.Equal("2. Екінші тармақ:\n1) бірінші тармақша;\n2) екінші тармақша.", text.Fragment("п. 2"));
            Assert.Equal("2) екінші тармақша.", text.Fragment("п. 2 2)"));
            Assert.Equal("", text.Fragment("п. 9"));
            Assert.Equal(new[] { "п. 9" }, text.Unknown("п. 1; п. 9"));
        }
    }
}
