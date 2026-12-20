using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using PddTest.Core.Common;
using PddTest.Core.Srs;
using PddTest.Core.Storage;
using Xunit;

namespace PddTest.Core.Tests
{
    public class StoreTests
    {
        [Fact]
        public void Migrations_create_all_tables_and_version()
        {
            var dir = TestData.TempDir();
            var path = Path.Combine(dir, "progress.db");
            using (var s = ProgressStore.Open(path, null, NullLog.Instance))
            {
                Assert.Equal(Migrations.LatestVersion, s.SchemaVersion);
                Assert.Equal(StoreRecovery.None, s.Recovery);
            }
            using var c = new SqliteConnection("Data Source=" + path);
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
            using var r = cmd.ExecuteReader();
            var tables = new System.Collections.Generic.List<string>();
            while (r.Read()) tables.Add(r.GetString(0));
            foreach (var t in new[] { "attempts", "answers", "question_state", "favorites", "notes", "media", "question_media", "settings", "sign_answers", "sign_state" })
                Assert.Contains(t, tables);
        }

        [Fact]
        public void Data_survives_reopen()
        {
            var dir = TestData.TempDir();
            var path = Path.Combine(dir, "progress.db");
            using (var s = ProgressStore.Open(path, null, NullLog.Instance))
            {
                s.SetFavorite("a", true);
                s.SetNote("a", "  менің жазбам ");
                s.RecordAnswer(new AnswerRecord { Mode = "practice", QuestionId = "a", Chosen = 2, Correct = false, AnsweredAtUtc = DateTime.UtcNow },
                    Leitner.Apply(null, "a", false, DateTime.Today, DateTime.UtcNow));
                var st = s.LoadSettings();
                st.PassPercent = 85;
                st.Theme = ThemeMode.Dark;
                s.SaveSettings(st);
            }
            using (var s = ProgressStore.Open(path, null, NullLog.Instance))
            {
                Assert.True(s.IsFavorite("a"));
                Assert.Equal("менің жазбам", s.GetNote("a"));
                Assert.Single(s.GetAnswers());
                Assert.Equal(1, s.GetState("a")!.Box);
                Assert.Equal(85, s.LoadSettings().PassPercent);
                Assert.Equal(ThemeMode.Dark, s.LoadSettings().Theme);
                s.SetNote("a", "");
                Assert.Equal("", s.GetNote("a"));
            }
        }

        [Fact]
        public void Damaged_file_is_replaced_by_newest_backup()
        {
            var dir = TestData.TempDir();
            var path = Path.Combine(dir, "progress.db");
            var backups = Path.Combine(dir, "backups");
            using (var s = ProgressStore.Open(path, backups, NullLog.Instance))
            {
                s.SetFavorite("kept", true);
                BackupManager.Create(s, backups, DateTime.Now);
            }
            SqliteConnection.ClearAllPools();
            File.WriteAllText(path, "this is not a database at all, definitely damaged");

            using (var s = ProgressStore.Open(path, backups, NullLog.Instance))
            {
                Assert.Equal(StoreRecovery.RestoredFromBackup, s.Recovery);
                Assert.True(s.IsFavorite("kept"));
            }
            Assert.Single(Directory.GetFiles(dir, "progress.db.corrupt-*"));
        }

        [Fact]
        public void Damaged_file_without_backup_gives_a_new_database()
        {
            var dir = TestData.TempDir();
            var path = Path.Combine(dir, "progress.db");
            File.WriteAllBytes(path, Enumerable.Repeat((byte)0x42, 5000).ToArray());
            using var s = ProgressStore.Open(path, Path.Combine(dir, "backups"), NullLog.Instance);
            Assert.Equal(StoreRecovery.CreatedNew, s.Recovery);
            s.SetFavorite("x", true);
            Assert.True(s.IsFavorite("x"));
        }

        [Fact]
        public void Only_five_backups_are_kept()
        {
            var dir = TestData.TempDir();
            using var s = ProgressStore.Open(Path.Combine(dir, "progress.db"), null, NullLog.Instance);
            var b = Path.Combine(dir, "backups");
            var t = new DateTime(2026, 1, 1, 12, 0, 0);
            for (int i = 0; i < 8; i++) BackupManager.Create(s, b, t.AddMinutes(i));
            var list = BackupManager.List(b);
            Assert.Equal(5, list.Count);
            Assert.Contains("20260101-120700", list[0]);
            Assert.True(BackupManager.HasBackupFor(b, t));
            Assert.False(BackupManager.HasBackupFor(b, t.AddDays(1)));
        }

        [Fact]
        public void Attempt_lifecycle()
        {
            using var s = ProgressStore.OpenInMemory();
            var id = s.StartAttempt("exam", 40, DateTime.UtcNow, "{}");
            Assert.NotNull(s.GetActiveAttempt("exam"));
            s.UpdateAttemptState(id, "{\"a\":1}");
            Assert.Equal("{\"a\":1}", s.GetActiveAttempt("exam")!.StateJson);
            s.FinishAttempt(id, DateTime.UtcNow, 40, 37, 92.5, true, 600);
            Assert.Null(s.GetActiveAttempt("exam"));
            var done = s.GetFinishedAttempts("exam").Single();
            Assert.Equal(37, done.Correct);
            Assert.True(done.Passed);
        }

        [Fact]
        public void Media_links_order_and_captions()
        {
            using var s = ProgressStore.OpenInMemory();
            long a = s.AddMedia(new MediaItem { Sha256 = new string('a', 64), Ext = ".png", OriginalName = "a.png", Size = 1 });
            long b = s.AddMedia(new MediaItem { Sha256 = new string('b', 64), Ext = ".mp4", Kind = MediaKind.Video, OriginalName = "b.mp4", Size = 1 });
            Assert.True(s.LinkMedia("q1", a));
            Assert.True(s.LinkMedia("q1", b, "бейне"));
            Assert.False(s.LinkMedia("q1", a));
            Assert.Equal(new[] { a, b }, s.GetLinks("q1").Select(l => l.MediaId));
            s.SetMediaOrder("q1", new[] { b, a });
            Assert.Equal(new[] { b, a }, s.GetLinks("q1").Select(l => l.MediaId));
            s.SetCaption("q1", a, "сурет");
            Assert.Equal("сурет", s.GetLinks("q1").Single(l => l.MediaId == a).Caption);
            s.DeleteMedia(a);
            Assert.Single(s.GetLinks("q1"));
            Assert.Contains("q1", s.QuestionIdsWithMedia());
        }
    }
}
