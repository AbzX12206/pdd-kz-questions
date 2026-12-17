using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PddTest.Core.Common;
using PddTest.Core.Media;
using PddTest.Core.Storage;
using Xunit;

namespace PddTest.Core.Tests
{
    public class MediaTests
    {
        private sealed class Env : IDisposable
        {
            public Env()
            {
                Dir = TestData.TempDir();
                Paths = new AppPaths(Path.Combine(Dir, "appdata"));
                Paths.EnsureCreated();
                Store = ProgressStore.Open(Paths.Database, Paths.BackupsDir, NullLog.Instance);
                Images = new FakeImages();
                Library = new MediaLibrary(Paths, Store, Images, NullLog.Instance);
                Src = Path.Combine(Dir, "src");
                Directory.CreateDirectory(Src);
            }

            public string Dir { get; }
            public string Src { get; }
            public AppPaths Paths { get; }
            public ProgressStore Store { get; }
            public FakeImages Images { get; }
            public MediaLibrary Library { get; }

            public void Dispose() => Store.Dispose();
        }

        private const long Max = 500L * 1024 * 1024;

        [Fact]
        public void Import_copies_under_sha_name_and_keeps_source()
        {
            using var e = new Env();
            var src = TestData.WriteFile(e.Src, "Мой знак.PNG", TestData.Png, 100);
            var before = File.ReadAllBytes(src);
            var r = e.Library.Import(src, Max);
            Assert.Equal(MediaImportStatus.Imported, r.Status);
            Assert.Equal("Мой знак.PNG", r.Item!.OriginalName);
            Assert.True(SafePath.IsStoredName(r.Item.FileName));
            Assert.True(File.Exists(e.Library.PathOf(r.Item)));
            Assert.True(File.Exists(e.Library.ThumbPathOf(r.Item)));
            Assert.Equal(800, r.Item.Width);
            Assert.Equal(before, File.ReadAllBytes(src));
            Assert.Empty(Directory.GetFiles(e.Paths.MediaDir, "*.tmp"));
        }

        [Fact]
        public void Duplicate_by_hash_is_not_copied_again()
        {
            using var e = new Env();
            var a = TestData.WriteFile(e.Src, "a.png", TestData.Png, 50);
            var b = TestData.WriteFile(e.Src, "copy of a.png", TestData.Png, 50);
            var r1 = e.Library.Import(a, Max);
            var r2 = e.Library.Import(b, Max);
            Assert.Equal(MediaImportStatus.Duplicate, r2.Status);
            Assert.Equal(r1.Item!.Id, r2.Item!.Id);
            Assert.Single(e.Store.GetAllMedia());
            Assert.Single(Directory.GetFiles(e.Paths.MediaDir));
        }

        [Theory]
        [InlineData("doc.txt", MediaImportStatus.UnsupportedFormat)]
        [InlineData("clip.webm", MediaImportStatus.UnsupportedVideo)]
        [InlineData("clip.mkv", MediaImportStatus.UnsupportedVideo)]
        public void Unsupported_formats_are_refused(string name, MediaImportStatus expected)
        {
            using var e = new Env();
            var f = TestData.WriteFile(e.Src, name, new byte[] { 1, 2, 3 });
            Assert.Equal(expected, e.Library.Import(f, Max).Status);
            Assert.Empty(e.Store.GetAllMedia());
        }

        [Fact]
        public void Renamed_file_with_wrong_content_is_refused()
        {
            using var e = new Env();
            var f = TestData.WriteFile(e.Src, "fake.jpg", TestData.Png, 10);
            Assert.Equal(MediaImportStatus.BadContent, e.Library.Import(f, Max).Status);
            Assert.Empty(Directory.GetFiles(e.Paths.MediaDir));
        }

        [Fact]
        public void Too_large_file_is_refused()
        {
            using var e = new Env();
            var f = TestData.WriteFile(e.Src, "big.mp4", TestData.Mp4, 2000);
            Assert.Equal(MediaImportStatus.TooLarge, e.Library.Import(f, 1000).Status);
            Assert.Empty(Directory.GetFiles(e.Paths.MediaDir));
        }

        [Fact]
        public void Undecodable_image_and_missing_webp_codec()
        {
            using var e = new Env();
            e.Images.Undecodable.Add(".png");
            var f = TestData.WriteFile(e.Src, "broken.png", TestData.Png, 10);
            Assert.Equal(MediaImportStatus.BadContent, e.Library.Import(f, Max).Status);
            Assert.Empty(Directory.GetFiles(e.Paths.MediaDir));

            e.Images.CanDecodeWebp = false;
            var w = TestData.WriteFile(e.Src, "a.webp", System.Text.Encoding.ASCII.GetBytes("RIFF0000WEBPVP8 "), 10);
            Assert.Equal(MediaImportStatus.WebpUnavailable, e.Library.Import(w, Max).Status);
        }

        [Fact]
        public void Video_import_has_no_thumbnail_call()
        {
            using var e = new Env();
            var f = TestData.WriteFile(e.Src, "v.mp4", TestData.Mp4, 100);
            var r = e.Library.Import(f, Max);
            Assert.Equal(MediaImportStatus.Imported, r.Status);
            Assert.Equal(MediaKind.Video, r.Item!.Kind);
            Assert.Equal(0, e.Images.Calls);
        }

        [Fact]
        public void Long_source_paths_and_names_work()
        {
            using var e = new Env();
            var deep = Path.Combine(e.Src, string.Join(Path.DirectorySeparatorChar.ToString(), Enumerable.Repeat("өте-ұзын-папка-атауы", 12)));
            var name = new string('ж', 110) + ".png"; // 220 bytes in UTF-8, under the 255-byte name limit
            var f = TestData.WriteFile(deep, name, TestData.Png, 10);
            Assert.True(f.Length > 260);
            var r = e.Library.Import(f, Max);
            Assert.Equal(MediaImportStatus.Imported, r.Status);
            Assert.True(r.Item!.OriginalName.Length <= 120);
            Assert.True(e.Library.PathOf(r.Item).Length < f.Length);
        }

        [Theory]
        [InlineData("../evil.png")]
        [InlineData("..\\evil.png")]
        [InlineData("/etc/passwd")]
        [InlineData("C:\\Windows\\x.png")]
        [InlineData("a/../../b.png")]
        public void SafePath_blocks_directory_traversal(string rel)
        {
            Assert.Throws<UnauthorizedAccessException>(() => SafePath.Combine("/tmp/media", rel));
        }

        [Fact]
        public void SafePath_allows_plain_names()
        {
            var p = SafePath.Combine(Path.GetTempPath(), "thumbs/abc.jpg");
            Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), p);
        }

        [Fact]
        public void Bulk_names_are_parsed()
        {
            var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["q0123"] = "q0123",
                ["peshekhody_passazhiry-006"] = "peshekhody_passazhiry-006",
                ["obshchie-001"] = "obshchie-001",
            };
            Assert.Equal((BulkMatchKind.QuestionId, "q0123", 1), BulkImport.Parse("q0123", ids));
            Assert.Equal((BulkMatchKind.QuestionId, "q0123", 2), BulkImport.Parse("q0123_2", ids));
            Assert.Equal((BulkMatchKind.QuestionId, "q0123", 1), BulkImport.Parse("Q0123", ids));
            Assert.Equal((BulkMatchKind.QuestionId, "peshekhody_passazhiry-006", 1), BulkImport.Parse("peshekhody_passazhiry-006", ids));
            Assert.Equal((BulkMatchKind.QuestionId, "peshekhody_passazhiry-006", 3), BulkImport.Parse("peshekhody_passazhiry-006_3", ids));
            Assert.Equal((BulkMatchKind.SignCode, "3.24", 1), BulkImport.Parse("sign_3.24", ids));
            Assert.Equal((BulkMatchKind.SignCode, "5.16.1", 2), BulkImport.Parse("sign_5.16.1_2", ids));
            Assert.Null(BulkImport.Parse("holiday_photo", ids));
            Assert.Null(BulkImport.Parse("q9999", ids));
        }

        [Theory]
        [InlineData("obshchie-001", "obshchie-001", 1)]
        [InlineData("obshchie-001_2", "obshchie-001", 2)]
        [InlineData("OBSHCHIE-001_3", "obshchie-001", 3)]
        [InlineData("peshekhody_passazhiry-006", "peshekhody_passazhiry-006", 1)]
        [InlineData("peshekhody_passazhiry-006_2", "peshekhody_passazhiry-006", 2)]
        [InlineData("a-b-c-001", "a-b-c-001", 1)]
        [InlineData("a-b-c-001_2", "a-b-c-001", 2)]
        [InlineData("x_y-z-010_12", "x_y-z-010", 12)]
        public void Bulk_names_with_real_id_format(string stem, string id, int position)
        {
            var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var q in TestData.RealBank.Questions) ids[q.Id] = q.Id;
            ids["a-b-c-001"] = "a-b-c-001";
            ids["x_y-z-010"] = "x_y-z-010";
            Assert.Equal((BulkMatchKind.QuestionId, id, position), BulkImport.Parse(stem, ids));
        }

        [Fact]
        public void Every_real_id_and_its_suffix_parse_back()
        {
            var bank = TestData.RealBank;
            var ids = bank.Questions.ToDictionary(q => q.Id, q => q.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var q in bank.Questions)
            {
                Assert.Equal((BulkMatchKind.QuestionId, q.Id, 1), BulkImport.Parse(q.Id, ids));
                Assert.Equal((BulkMatchKind.QuestionId, q.Id, 2), BulkImport.Parse(q.Id + "_2", ids));
            }
        }

        [Fact]
        public void Real_folder_plan_uses_real_ids_and_sign_codes()
        {
            using var e = new Env();
            var bank = TestData.RealBank;
            var files = new[]
            {
                TestData.WriteFile(e.Src, "obshchie-001.png", TestData.Png),
                TestData.WriteFile(e.Src, "obshchie-001_2.jpg", TestData.Jpg),
                TestData.WriteFile(e.Src, "sign_3.24.png", TestData.Png),
                TestData.WriteFile(e.Src, "q0123.png", TestData.Png),
            };
            var plan = BulkImport.Plan(files, bank);
            Assert.Equal(new[] { 1, 2 }, plan.Items.Where(i => i.Key == "obshchie-001").Select(i => i.Position).OrderBy(x => x));
            var sign = plan.Items.Single(i => i.Kind == BulkMatchKind.SignCode);
            Assert.Equal("3.24", sign.Key);
            Assert.Equal(bank.Questions.Where(q => q.SignCodes.Contains("3.24")).Select(q => q.Id).OrderBy(x => x), sign.QuestionIds.OrderBy(x => x));
            Assert.True(sign.QuestionIds.Count > 1);
            Assert.Single(plan.Skipped); // q0123: no such id in the real base
        }

        [Fact]
        public void Bulk_plan_on_real_base_and_apply_with_undo()
        {
            using var e = new Env();
            var bank = TestData.RealBank;
            var withSign = bank.Questions.First(q => q.SignCodes.Count > 0);
            var code = withSign.SignCodes[0];
            var signTargets = bank.Questions.Count(q => q.SignCodes.Contains(code));
            var id = bank.Questions[5].Id;

            var files = new[]
            {
                TestData.WriteFile(e.Src, id + ".png", TestData.Png, 10, 1),
                TestData.WriteFile(e.Src, id + "_2.jpg", TestData.Jpg, 10, 2),
                TestData.WriteFile(e.Src, "sign_" + code + ".png", TestData.Png, 10, 3),
                TestData.WriteFile(e.Src, "sign_99.99.png", TestData.Png, 10, 4),
                TestData.WriteFile(e.Src, "random.png", TestData.Png, 10, 5),
                TestData.WriteFile(e.Src, "notes.txt", new byte[] { 1 }),
            };
            var plan = BulkImport.Plan(files, bank);
            Assert.Equal(3, plan.FileCount);
            Assert.Equal(2 + signTargets, plan.LinkCount);
            Assert.Equal(3, plan.Skipped.Count);

            var res = BulkImport.Apply(e.Library, plan, Max);
            Assert.Equal(3, res.Imported);
            Assert.Empty(res.Failed);
            var links = e.Library.GetForQuestion(id);
            Assert.Equal(2, links.Count);
            Assert.Equal(".png", links[0].Item.Ext); // _2 comes second
            Assert.Equal(".jpg", links[1].Item.Ext);
            Assert.Single(e.Library.GetForQuestion(withSign.Id), l => l.Item.OriginalName.StartsWith("sign_"));
            Assert.True(File.Exists(e.Paths.MediaIndex));

            BulkImport.Undo(e.Library, res.Undo);
            Assert.Empty(e.Store.GetAllLinks());
            Assert.Empty(e.Store.GetAllMedia());
        }

        [Fact]
        public void Undo_keeps_media_that_existed_before()
        {
            using var e = new Env();
            var bank = TestData.Bank(TestData.Q("q1"), TestData.Q("q2"));
            var existing = e.Library.Import(TestData.WriteFile(e.Src, "x.png", TestData.Png, 10), Max).Item!;
            e.Library.Link("q2", existing.Id);
            var plan = BulkImport.Plan(new[] { TestData.WriteFile(e.Src, "q1.png", TestData.Png, 10) }, bank); // same bytes as x.png
            var res = BulkImport.Apply(e.Library, plan, Max);
            Assert.Equal(1, res.Duplicates);
            BulkImport.Undo(e.Library, res.Undo);
            Assert.Single(e.Store.GetAllMedia());
            Assert.Single(e.Library.GetForQuestion("q2"));
            Assert.Empty(e.Library.GetForQuestion("q1"));
        }

        [Fact]
        public void Package_round_trip_to_another_computer()
        {
            using var a = new Env();
            var img = a.Library.Import(TestData.WriteFile(a.Src, "pic.png", TestData.Png, 30), Max).Item!;
            var vid = a.Library.Import(TestData.WriteFile(a.Src, "clip.mp4", TestData.Mp4, 30), Max).Item!;
            a.Library.Link("q1", img.Id, "қиылыс");
            a.Library.Link("q1", vid.Id);
            a.Library.Link("q2", img.Id);
            var zip = Path.Combine(a.Dir, "media-pack.zip");
            Assert.Equal(2, MediaPackage.Export(a.Library, zip));

            using var b = new Env();
            var r = MediaPackage.Import(b.Library, zip, Max);
            Assert.False(r.InvalidPackage);
            Assert.Equal(2, r.Imported);
            Assert.Equal(3, r.Links);
            var q1 = b.Library.GetForQuestion("q1");
            Assert.Equal(new[] { ".png", ".mp4" }, q1.Select(x => x.Item.Ext));
            Assert.Equal("қиылыс", q1[0].Link.Caption);

            // Importing again adds nothing.
            var again = MediaPackage.Import(b.Library, zip, Max);
            Assert.Equal(0, again.Imported);
            Assert.Equal(2, again.Duplicates);
            Assert.Equal(0, again.Links);
        }

        [Fact]
        public void Package_with_tampered_or_hostile_entries_is_filtered()
        {
            using var e = new Env();
            var zip = Path.Combine(e.Dir, "bad.zip");
            var sha = new string('a', 64);
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                var idx = z.CreateEntry("media_index.json");
                using (var w = new StreamWriter(idx.Open()))
                    w.Write("{\"version\":1,\"media\":[{\"sha256\":\"" + sha + "\",\"kind\":\"image\",\"ext\":\".png\",\"original_name\":\"x.png\",\"size\":20}," +
                            "{\"sha256\":\"../../evil\",\"kind\":\"image\",\"ext\":\".png\",\"original_name\":\"e.png\",\"size\":1}]," +
                            "\"links\":[{\"question_id\":\"q1\",\"sha256\":\"" + sha + "\",\"position\":0}]}");
                var m = z.CreateEntry("media/" + sha + ".png");
                using (var s = m.Open()) s.Write(TestData.Png.Concat(new byte[] { 9, 9 }).ToArray()); // hash does not match the name
                z.CreateEntry("../../evil.png");
            }
            var r = MediaPackage.Import(e.Library, zip, Max);
            Assert.False(r.InvalidPackage);
            Assert.Equal(0, r.Imported);
            Assert.Equal(2, r.Skipped);
            Assert.Empty(e.Store.GetAllLinks());
            Assert.False(File.Exists(Path.Combine(e.Dir, "evil.png")));
        }

        [Fact]
        public void Not_a_zip_is_reported()
        {
            using var e = new Env();
            var f = Path.Combine(e.Dir, "x.zip");
            File.WriteAllText(f, "no");
            Assert.True(MediaPackage.Import(e.Library, f, Max).InvalidPackage);
        }

        [Fact]
        public void Links_are_restored_from_media_index_after_database_loss()
        {
            using var e = new Env();
            var img = e.Library.Import(TestData.WriteFile(e.Src, "p.png", TestData.Png, 10), Max).Item!;
            e.Library.Link("q7", img.Id, "қолтаңба");

            using var fresh = ProgressStore.OpenInMemory();
            var lib2 = new MediaLibrary(e.Paths, fresh, e.Images, NullLog.Instance);
            Assert.Equal(1, lib2.RestoreFromIndex());
            var restored = lib2.GetForQuestion("q7").Single();
            Assert.Equal("қолтаңба", restored.Link.Caption);
        }

        [Fact]
        public void Delete_removes_file_thumb_and_links()
        {
            using var e = new Env();
            var img = e.Library.Import(TestData.WriteFile(e.Src, "p.png", TestData.Png, 10), Max).Item!;
            e.Library.Link("q1", img.Id);
            e.Library.Delete(img.Id);
            Assert.False(File.Exists(e.Library.PathOf(img)));
            Assert.False(File.Exists(e.Library.ThumbPathOf(img)));
            Assert.Empty(e.Store.GetAllLinks());
        }
    }
}
