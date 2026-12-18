using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PddTest.Core.Common;
using PddTest.Core.Srs;

namespace PddTest.Core.Storage
{
    public enum StoreRecovery
    {
        None,
        RestoredFromBackup,
        CreatedNew,
    }

    /// <summary>
    /// progress.db: answers, attempts, Leitner state, favorites, notes, media and settings.
    /// One connection guarded by a lock; callers run it off the UI thread.
    /// </summary>
    public sealed partial class ProgressStore : IDisposable
    {
        private static readonly object InitGate = new object();
        private static bool _initialized;
        private readonly SqliteConnection _db;
        private readonly object _gate = new object();

        private ProgressStore(SqliteConnection db, string path)
        {
            _db = db;
            Path = path;
        }

        public string Path { get; }
        public StoreRecovery Recovery { get; private set; }
        public int SchemaVersion { get; private set; }

        public static void InitSqlite()
        {
            lock (InitGate)
            {
                if (_initialized) return;
                SQLitePCL.Batteries_V2.Init();
                _initialized = true;
            }
        }

        /// <summary>
        /// Opens (or creates) the database and applies migrations. A damaged file is moved aside and replaced by
        /// the newest working backup or, failing that, by an empty database. The app never crashes on a bad file.
        /// </summary>
        public static ProgressStore Open(string path, string? backupsDir, ILog log)
        {
            InitSqlite();
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
            try
            {
                return OpenChecked(path);
            }
            catch (Exception ex)
            {
                log.Error("progress.db is damaged, recovering", ex);
            }

            SqliteConnection.ClearAllPools();
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            try
            {
                if (File.Exists(path)) File.Move(path, path + ".corrupt-" + stamp);
                foreach (var side in new[] { "-wal", "-shm", "-journal" })
                    if (File.Exists(path + side)) File.Delete(path + side);
            }
            catch (Exception ex)
            {
                log.Error("Could not move damaged database aside", ex);
            }

            if (backupsDir != null)
            {
                foreach (var backup in BackupManager.List(backupsDir))
                {
                    try
                    {
                        File.Copy(backup, path, true);
                        var restored = OpenChecked(path);
                        restored.Recovery = StoreRecovery.RestoredFromBackup;
                        log.Warn("Restored progress.db from backup " + System.IO.Path.GetFileName(backup));
                        return restored;
                    }
                    catch (Exception ex)
                    {
                        log.Error("Backup is not usable: " + System.IO.Path.GetFileName(backup), ex);
                        SqliteConnection.ClearAllPools();
                        TryDelete(path);
                    }
                }
            }

            TryDelete(path);
            var fresh = OpenChecked(path);
            fresh.Recovery = StoreRecovery.CreatedNew;
            return fresh;
        }

        /// <summary>In-memory store for tests.</summary>
        public static ProgressStore OpenInMemory()
        {
            InitSqlite();
            var db = new SqliteConnection("Data Source=:memory:");
            db.Open();
            var store = new ProgressStore(db, ":memory:");
            store.Migrate();
            return store;
        }

        private static ProgressStore OpenChecked(string path)
        {
            var cs = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString();
            var db = new SqliteConnection(cs);
            try
            {
                db.Open();
                using (var cmd = db.CreateCommand())
                {
                    cmd.CommandText = "PRAGMA quick_check;";
                    var res = Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                    if (!string.Equals(res, "ok", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("quick_check: " + res);
                }
                Exec(db, "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON;");
                var store = new ProgressStore(db, path);
                store.Migrate();
                return store;
            }
            catch
            {
                db.Dispose();
                throw;
            }
        }

        private void Migrate()
        {
            int version = Convert.ToInt32(Scalar("PRAGMA user_version;"), CultureInfo.InvariantCulture);
            if (version > Migrations.LatestVersion)
                throw new InvalidDataException("Database is newer than the app: v" + version);
            for (int v = version; v < Migrations.LatestVersion; v++)
            {
                using var tx = _db.BeginTransaction();
                using (var cmd = _db.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = Migrations.All[v] + "\nPRAGMA user_version = " + (v + 1) + ";";
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            Exec(_db, "PRAGMA foreign_keys=ON;");
            SchemaVersion = Migrations.LatestVersion;
        }

        public void Dispose()
        {
            lock (_gate)
            {
                try { Exec(_db, "PRAGMA wal_checkpoint(TRUNCATE);"); } catch (Exception) { /* closing anyway */ }
                _db.Dispose();
            }
        }

        // ---------- backup ----------

        /// <summary>Consistent copy of the live database (SQLite online backup).</summary>
        public void BackupTo(string file)
        {
            lock (_gate)
            {
                InitSqlite();
                using var dest = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
                dest.Open();
                _db.BackupDatabase(dest);
            }
        }

        // ---------- settings ----------

        public string? GetSetting(string key)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT value FROM settings WHERE key=$k", ("$k", key));
                return cmd.ExecuteScalar() as string;
            }
        }

        public void SetSetting(string key, string? value)
        {
            lock (_gate)
            {
                if (value == null)
                {
                    using var del = Cmd("DELETE FROM settings WHERE key=$k", ("$k", key));
                    del.ExecuteNonQuery();
                    return;
                }
                using var cmd = Cmd("INSERT INTO settings(key,value) VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=excluded.value", ("$k", key), ("$v", value));
                cmd.ExecuteNonQuery();
            }
        }

        public T? GetJson<T>(string key) where T : class
        {
            var s = GetSetting(key);
            if (string.IsNullOrEmpty(s)) return null;
            try { return JsonSerializer.Deserialize<T>(s!, Json.Options); }
            catch (JsonException) { return null; }
        }

        public void SetJson<T>(string key, T? value) where T : class
            => SetSetting(key, value == null ? null : JsonSerializer.Serialize(value, Json.Options));

        public AppSettings LoadSettings()
        {
            var s = GetJson<AppSettings>("app") ?? new AppSettings();
            s.Normalize();
            return s;
        }

        public void SaveSettings(AppSettings settings) => SetJson("app", settings);

        // ---------- attempts ----------

        public long StartAttempt(string mode, int total, DateTime startedUtc, string? stateJson)
        {
            lock (_gate)
            {
                using var cmd = Cmd("INSERT INTO attempts(mode,status,started_at,total,state_json) VALUES($m,'active',$s,$t,$j); SELECT last_insert_rowid();",
                    ("$m", mode), ("$s", D(startedUtc)), ("$t", total), ("$j", stateJson));
                return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        public void UpdateAttemptState(long id, string stateJson)
        {
            lock (_gate)
            {
                using var cmd = Cmd("UPDATE attempts SET state_json=$j WHERE id=$id AND status='active'", ("$j", stateJson), ("$id", id));
                cmd.ExecuteNonQuery();
            }
        }

        public void FinishAttempt(long id, DateTime finishedUtc, int total, int correct, double percent, bool? passed, double durationSec)
        {
            lock (_gate)
            {
                using var cmd = Cmd(
                    "UPDATE attempts SET status='finished', finished_at=$f, total=$t, correct=$c, percent=$p, passed=$ps, duration_sec=$d, state_json=NULL WHERE id=$id",
                    ("$f", D(finishedUtc)), ("$t", total), ("$c", correct), ("$p", percent), ("$ps", passed.HasValue ? (object)(passed.Value ? 1 : 0) : null),
                    ("$d", durationSec), ("$id", id));
                cmd.ExecuteNonQuery();
            }
        }

        public void AbandonAttempt(long id)
        {
            lock (_gate)
            {
                using var cmd = Cmd("UPDATE attempts SET status='abandoned', state_json=NULL WHERE id=$id AND status='active'", ("$id", id));
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Latest unfinished attempt of a mode (crash recovery).</summary>
        public AttemptRecord? GetActiveAttempt(string mode)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT * FROM attempts WHERE mode=$m AND status='active' AND state_json IS NOT NULL ORDER BY id DESC LIMIT 1", ("$m", mode));
                using var r = cmd.ExecuteReader();
                return r.Read() ? ReadAttempt(r) : null;
            }
        }

        public IReadOnlyList<AttemptRecord> GetFinishedAttempts(string mode, int limit = 100)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT * FROM attempts WHERE mode=$m AND status='finished' ORDER BY finished_at DESC LIMIT $l", ("$m", mode), ("$l", limit));
                using var r = cmd.ExecuteReader();
                var list = new List<AttemptRecord>();
                while (r.Read()) list.Add(ReadAttempt(r));
                return list;
            }
        }

        private static AttemptRecord ReadAttempt(SqliteDataReader r) => new AttemptRecord
        {
            Id = r.GetInt64(r.GetOrdinal("id")),
            Mode = r.GetString(r.GetOrdinal("mode")),
            Status = r.GetString(r.GetOrdinal("status")),
            StartedAtUtc = P(r.GetString(r.GetOrdinal("started_at"))),
            FinishedAtUtc = r.IsDBNull(r.GetOrdinal("finished_at")) ? (DateTime?)null : P(r.GetString(r.GetOrdinal("finished_at"))),
            Total = r.GetInt32(r.GetOrdinal("total")),
            Correct = r.GetInt32(r.GetOrdinal("correct")),
            Percent = r.IsDBNull(r.GetOrdinal("percent")) ? (double?)null : r.GetDouble(r.GetOrdinal("percent")),
            Passed = r.IsDBNull(r.GetOrdinal("passed")) ? (bool?)null : r.GetInt32(r.GetOrdinal("passed")) != 0,
            DurationSeconds = r.IsDBNull(r.GetOrdinal("duration_sec")) ? (double?)null : r.GetDouble(r.GetOrdinal("duration_sec")),
            StateJson = r.IsDBNull(r.GetOrdinal("state_json")) ? null : r.GetString(r.GetOrdinal("state_json")),
        };

        // ---------- answers and Leitner state ----------

        /// <summary>Saves an answer and the updated learning state in one transaction.</summary>
        public void RecordAnswer(AnswerRecord answer, QuestionState? newState)
        {
            lock (_gate)
            {
                using var tx = _db.BeginTransaction();
                using (var cmd = Cmd("INSERT INTO answers(attempt_id,mode,question_id,chosen,correct,answered_at) VALUES($a,$m,$q,$c,$ok,$t)",
                    ("$a", answer.AttemptId == 0 ? null : (object)answer.AttemptId), ("$m", answer.Mode), ("$q", answer.QuestionId),
                    ("$c", answer.Chosen), ("$ok", answer.Correct ? 1 : 0), ("$t", D(answer.AnsweredAtUtc))))
                {
                    cmd.Transaction = tx;
                    cmd.ExecuteNonQuery();
                }
                if (newState != null) SaveStateCore(newState, tx);
                tx.Commit();
            }
        }

        public IReadOnlyList<AnswerRecord> GetAnswers(DateTime? sinceUtc = null)
        {
            lock (_gate)
            {
                using var cmd = sinceUtc.HasValue
                    ? Cmd("SELECT attempt_id,mode,question_id,chosen,correct,answered_at FROM answers WHERE answered_at >= $s ORDER BY id", ("$s", D(sinceUtc.Value)))
                    : Cmd("SELECT attempt_id,mode,question_id,chosen,correct,answered_at FROM answers ORDER BY id");
                using var r = cmd.ExecuteReader();
                var list = new List<AnswerRecord>();
                while (r.Read())
                {
                    list.Add(new AnswerRecord
                    {
                        AttemptId = r.IsDBNull(0) ? 0 : r.GetInt64(0),
                        Mode = r.GetString(1),
                        QuestionId = r.GetString(2),
                        Chosen = r.GetInt32(3),
                        Correct = r.GetInt32(4) != 0,
                        AnsweredAtUtc = P(r.GetString(5)),
                    });
                }
                return list;
            }
        }

        public QuestionState? GetState(string questionId)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT * FROM question_state WHERE question_id=$q", ("$q", questionId));
                using var r = cmd.ExecuteReader();
                return r.Read() ? ReadState(r) : null;
            }
        }

        public IReadOnlyList<QuestionState> GetAllStates()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT * FROM question_state");
                using var r = cmd.ExecuteReader();
                var list = new List<QuestionState>();
                while (r.Read()) list.Add(ReadState(r));
                return list;
            }
        }

        public void SaveState(QuestionState s)
        {
            lock (_gate) SaveStateCore(s, null);
        }

        private void SaveStateCore(QuestionState s, SqliteTransaction? tx)
        {
            using var cmd = Cmd(@"INSERT INTO question_state(question_id,box,due,errors,corrects,last_at,last_correct) VALUES($q,$b,$d,$e,$c,$l,$lc)
ON CONFLICT(question_id) DO UPDATE SET box=excluded.box, due=excluded.due, errors=excluded.errors, corrects=excluded.corrects, last_at=excluded.last_at, last_correct=excluded.last_correct",
                ("$q", s.QuestionId), ("$b", s.Box), ("$d", s.Due.HasValue ? s.Due.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null),
                ("$e", s.Errors), ("$c", s.Corrects), ("$l", s.LastAnsweredUtc.HasValue ? D(s.LastAnsweredUtc.Value) : null),
                ("$lc", s.LastCorrect.HasValue ? (object)(s.LastCorrect.Value ? 1 : 0) : null));
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
        }

        private static QuestionState ReadState(SqliteDataReader r) => new QuestionState
        {
            QuestionId = r.GetString(r.GetOrdinal("question_id")),
            Box = r.GetInt32(r.GetOrdinal("box")),
            Due = r.IsDBNull(r.GetOrdinal("due")) ? (DateTime?)null : DateTime.ParseExact(r.GetString(r.GetOrdinal("due")), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Errors = r.GetInt32(r.GetOrdinal("errors")),
            Corrects = r.GetInt32(r.GetOrdinal("corrects")),
            LastAnsweredUtc = r.IsDBNull(r.GetOrdinal("last_at")) ? (DateTime?)null : P(r.GetString(r.GetOrdinal("last_at"))),
            LastCorrect = r.IsDBNull(r.GetOrdinal("last_correct")) ? (bool?)null : r.GetInt32(r.GetOrdinal("last_correct")) != 0,
        };

        // ---------- favorites and notes ----------

        public bool IsFavorite(string questionId)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT 1 FROM favorites WHERE question_id=$q", ("$q", questionId));
                return cmd.ExecuteScalar() != null;
            }
        }

        public void SetFavorite(string questionId, bool favorite)
        {
            lock (_gate)
            {
                using var cmd = favorite
                    ? Cmd("INSERT OR IGNORE INTO favorites(question_id,added_at) VALUES($q,$t)", ("$q", questionId), ("$t", D(DateTime.UtcNow)))
                    : Cmd("DELETE FROM favorites WHERE question_id=$q", ("$q", questionId));
                cmd.ExecuteNonQuery();
            }
        }

        public IReadOnlyList<string> GetFavorites()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT question_id FROM favorites ORDER BY added_at DESC");
                using var r = cmd.ExecuteReader();
                var list = new List<string>();
                while (r.Read()) list.Add(r.GetString(0));
                return list;
            }
        }

        public string GetNote(string questionId)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT text FROM notes WHERE question_id=$q", ("$q", questionId));
                return cmd.ExecuteScalar() as string ?? "";
            }
        }

        /// <summary>Empty or whitespace text deletes the note.</summary>
        public void SetNote(string questionId, string? text)
        {
            lock (_gate)
            {
                using var cmd = string.IsNullOrWhiteSpace(text)
                    ? Cmd("DELETE FROM notes WHERE question_id=$q", ("$q", questionId))
                    : Cmd("INSERT INTO notes(question_id,text,updated_at) VALUES($q,$t,$u) ON CONFLICT(question_id) DO UPDATE SET text=excluded.text, updated_at=excluded.updated_at",
                        ("$q", questionId), ("$t", text!.Trim()), ("$u", D(DateTime.UtcNow)));
                cmd.ExecuteNonQuery();
            }
        }

        public IReadOnlyList<NoteRecord> GetAllNotes()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT question_id,text,updated_at FROM notes ORDER BY updated_at DESC");
                using var r = cmd.ExecuteReader();
                var list = new List<NoteRecord>();
                while (r.Read()) list.Add(new NoteRecord { QuestionId = r.GetString(0), Text = r.GetString(1), UpdatedAtUtc = P(r.GetString(2)) });
                return list;
            }
        }

        // ---------- media ----------

        public long AddMedia(MediaItem m)
        {
            lock (_gate)
            {
                using var cmd = Cmd(@"INSERT INTO media(sha256,kind,ext,original_name,size,duration_ms,width,height,added_at)
VALUES($s,$k,$e,$n,$z,$d,$w,$h,$t); SELECT last_insert_rowid();",
                    ("$s", m.Sha256), ("$k", m.Kind == MediaKind.Video ? "video" : "image"), ("$e", m.Ext), ("$n", m.OriginalName), ("$z", m.Size),
                    ("$d", m.DurationMs), ("$w", m.Width), ("$h", m.Height), ("$t", D(m.AddedAtUtc == default ? DateTime.UtcNow : m.AddedAtUtc)));
                m.Id = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                return m.Id;
            }
        }

        public MediaItem? FindMediaBySha(string sha256)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT * FROM media WHERE sha256=$s", ("$s", sha256));
                using var r = cmd.ExecuteReader();
                return r.Read() ? ReadMedia(r) : null;
            }
        }

        public MediaItem? GetMedia(long id)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT * FROM media WHERE id=$i", ("$i", id));
                using var r = cmd.ExecuteReader();
                return r.Read() ? ReadMedia(r) : null;
            }
        }

        public IReadOnlyList<MediaItem> GetAllMedia()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT * FROM media ORDER BY added_at DESC, id DESC");
                using var r = cmd.ExecuteReader();
                var list = new List<MediaItem>();
                while (r.Read()) list.Add(ReadMedia(r));
                return list;
            }
        }

        public void UpdateMediaInfo(long id, long? durationMs, int? width, int? height)
        {
            lock (_gate)
            {
                using var cmd = Cmd("UPDATE media SET duration_ms=COALESCE($d,duration_ms), width=COALESCE($w,width), height=COALESCE($h,height) WHERE id=$i",
                    ("$d", durationMs), ("$w", width), ("$h", height), ("$i", id));
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Deletes the media row and its links. The caller deletes the file.</summary>
        public void DeleteMedia(long id)
        {
            lock (_gate)
            {
                using var tx = _db.BeginTransaction();
                using (var a = Cmd("DELETE FROM question_media WHERE media_id=$i", ("$i", id))) { a.Transaction = tx; a.ExecuteNonQuery(); }
                using (var b = Cmd("DELETE FROM media WHERE id=$i", ("$i", id))) { b.Transaction = tx; b.ExecuteNonQuery(); }
                tx.Commit();
            }
        }

        private static MediaItem ReadMedia(SqliteDataReader r) => new MediaItem
        {
            Id = r.GetInt64(r.GetOrdinal("id")),
            Sha256 = r.GetString(r.GetOrdinal("sha256")),
            Kind = r.GetString(r.GetOrdinal("kind")) == "video" ? MediaKind.Video : MediaKind.Image,
            Ext = r.GetString(r.GetOrdinal("ext")),
            OriginalName = r.GetString(r.GetOrdinal("original_name")),
            Size = r.GetInt64(r.GetOrdinal("size")),
            DurationMs = r.IsDBNull(r.GetOrdinal("duration_ms")) ? (long?)null : r.GetInt64(r.GetOrdinal("duration_ms")),
            Width = r.IsDBNull(r.GetOrdinal("width")) ? (int?)null : r.GetInt32(r.GetOrdinal("width")),
            Height = r.IsDBNull(r.GetOrdinal("height")) ? (int?)null : r.GetInt32(r.GetOrdinal("height")),
            AddedAtUtc = P(r.GetString(r.GetOrdinal("added_at"))),
        };

        // ---------- question ↔ media links ----------

        /// <summary>Links media to a question at the end of its list. Returns false if already linked.</summary>
        public bool LinkMedia(string questionId, long mediaId, string caption = "", int? position = null)
        {
            lock (_gate)
            {
                using (var exists = Cmd("SELECT 1 FROM question_media WHERE question_id=$q AND media_id=$m", ("$q", questionId), ("$m", mediaId)))
                    if (exists.ExecuteScalar() != null) return false;
                int pos = position ?? Convert.ToInt32(Scalar("SELECT COALESCE(MAX(position)+1,0) FROM question_media WHERE question_id=$q", ("$q", questionId)), CultureInfo.InvariantCulture);
                using var cmd = Cmd("INSERT INTO question_media(question_id,media_id,position,caption) VALUES($q,$m,$p,$c)",
                    ("$q", questionId), ("$m", mediaId), ("$p", pos), ("$c", caption ?? ""));
                cmd.ExecuteNonQuery();
                return true;
            }
        }

        public void UnlinkMedia(string questionId, long mediaId)
        {
            lock (_gate)
            {
                using var cmd = Cmd("DELETE FROM question_media WHERE question_id=$q AND media_id=$m", ("$q", questionId), ("$m", mediaId));
                cmd.ExecuteNonQuery();
            }
        }

        public void SetCaption(string questionId, long mediaId, string caption)
        {
            lock (_gate)
            {
                using var cmd = Cmd("UPDATE question_media SET caption=$c WHERE question_id=$q AND media_id=$m", ("$c", caption ?? ""), ("$q", questionId), ("$m", mediaId));
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Rewrites positions in the given order (drag and drop reorder).</summary>
        public void SetMediaOrder(string questionId, IReadOnlyList<long> mediaIds)
        {
            lock (_gate)
            {
                using var tx = _db.BeginTransaction();
                for (int i = 0; i < mediaIds.Count; i++)
                {
                    using var cmd = Cmd("UPDATE question_media SET position=$p WHERE question_id=$q AND media_id=$m", ("$p", i), ("$q", questionId), ("$m", mediaIds[i]));
                    cmd.Transaction = tx;
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }

        public IReadOnlyList<QuestionMediaLink> GetLinks(string questionId)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT question_id,media_id,position,caption FROM question_media WHERE question_id=$q ORDER BY position, media_id", ("$q", questionId));
                return ReadLinks(cmd);
            }
        }

        public IReadOnlyList<QuestionMediaLink> GetAllLinks()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT question_id,media_id,position,caption FROM question_media ORDER BY question_id, position, media_id");
                return ReadLinks(cmd);
            }
        }

        public int CountLinks(long mediaId)
        {
            lock (_gate)
                return Convert.ToInt32(Scalar("SELECT COUNT(*) FROM question_media WHERE media_id=$m", ("$m", mediaId)), CultureInfo.InvariantCulture);
        }

        public HashSet<string> QuestionIdsWithMedia()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT DISTINCT question_id FROM question_media");
                using var r = cmd.ExecuteReader();
                var set = new HashSet<string>(StringComparer.Ordinal);
                while (r.Read()) set.Add(r.GetString(0));
                return set;
            }
        }

        private static IReadOnlyList<QuestionMediaLink> ReadLinks(SqliteCommand cmd)
        {
            using var r = cmd.ExecuteReader();
            var list = new List<QuestionMediaLink>();
            while (r.Read())
                list.Add(new QuestionMediaLink { QuestionId = r.GetString(0), MediaId = r.GetInt64(1), Position = r.GetInt32(2), Caption = r.GetString(3) });
            return list;
        }

        // ---------- helpers ----------

        private SqliteCommand Cmd(string sql, params (string name, object? value)[] args)
        {
            var cmd = _db.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (name, value) in args)
                cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
            return cmd;
        }

        private object? Scalar(string sql, params (string, object?)[] args)
        {
            using var cmd = Cmd(sql, args);
            return cmd.ExecuteScalar();
        }

        private static void Exec(SqliteConnection db, string sql)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { /* best effort */ }
        }

        internal static string D(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("o", CultureInfo.InvariantCulture);

        internal static DateTime P(string s) => DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
    }
}
