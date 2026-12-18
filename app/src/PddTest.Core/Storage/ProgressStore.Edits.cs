using System;
using System.Collections.Generic;

namespace PddTest.Core.Storage
{
    /// <summary>Stored row of question_edits (the question itself as JSON in the questions.json schema).</summary>
    public sealed class EditRecord
    {
        public string QuestionId { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Json { get; set; } = "";
        public string BaseFingerprint { get; set; } = "";
        public string? BaseJson { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }
    }

    public sealed class HistoryRecord
    {
        public long Id { get; set; }
        public string QuestionId { get; set; } = "";
        public DateTime SavedUtc { get; set; }
        public string Action { get; set; } = "";
        public string? Json { get; set; }
    }

    public sealed partial class ProgressStore
    {
        /// <summary>Versions kept per question in question_history.</summary>
        public const int HistoryLimit = 10;

        public IReadOnlyList<EditRecord> GetEdits()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT question_id,kind,json,base_fingerprint,base_json,created_at,updated_at FROM question_edits ORDER BY question_id");
                using var r = cmd.ExecuteReader();
                var list = new List<EditRecord>();
                while (r.Read())
                    list.Add(new EditRecord
                    {
                        QuestionId = r.GetString(0),
                        Kind = r.GetString(1),
                        Json = r.GetString(2),
                        BaseFingerprint = r.GetString(3),
                        BaseJson = r.IsDBNull(4) ? null : r.GetString(4),
                        CreatedUtc = P(r.GetString(5)),
                        UpdatedUtc = P(r.GetString(6)),
                    });
                return list;
            }
        }

        public void UpsertEdit(EditRecord e)
        {
            lock (_gate)
            {
                using var cmd = Cmd(@"INSERT INTO question_edits(question_id,kind,json,base_fingerprint,base_json,created_at,updated_at)
VALUES($q,$k,$j,$f,$b,$c,$u)
ON CONFLICT(question_id) DO UPDATE SET kind=excluded.kind, json=excluded.json, base_fingerprint=excluded.base_fingerprint,
  base_json=excluded.base_json, updated_at=excluded.updated_at",
                    ("$q", e.QuestionId), ("$k", e.Kind), ("$j", e.Json), ("$f", e.BaseFingerprint), ("$b", e.BaseJson),
                    ("$c", D(e.CreatedUtc)), ("$u", D(e.UpdatedUtc)));
                cmd.ExecuteNonQuery();
            }
        }

        public void DeleteEdit(string questionId)
        {
            lock (_gate)
            {
                using var cmd = Cmd("DELETE FROM question_edits WHERE question_id=$q", ("$q", questionId));
                cmd.ExecuteNonQuery();
            }
        }

        public HashSet<string> GetHidden()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT question_id FROM question_hidden");
                using var r = cmd.ExecuteReader();
                var set = new HashSet<string>(StringComparer.Ordinal);
                while (r.Read()) set.Add(r.GetString(0));
                return set;
            }
        }

        public void SetHidden(string questionId, bool hidden)
        {
            lock (_gate)
            {
                using var cmd = hidden
                    ? Cmd("INSERT OR IGNORE INTO question_hidden(question_id,hidden_at) VALUES($q,$t)", ("$q", questionId), ("$t", D(DateTime.UtcNow)))
                    : Cmd("DELETE FROM question_hidden WHERE question_id=$q", ("$q", questionId));
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Adds a history entry and keeps only the last <see cref="HistoryLimit"/> for that question.</summary>
        public void AddHistory(string questionId, DateTime savedUtc, string action, string? json)
        {
            lock (_gate)
            {
                using (var cmd = Cmd("INSERT INTO question_history(question_id,saved_at,action,json) VALUES($q,$t,$a,$j)",
                    ("$q", questionId), ("$t", D(savedUtc)), ("$a", action), ("$j", json)))
                    cmd.ExecuteNonQuery();
                using (var trim = Cmd(@"DELETE FROM question_history WHERE question_id=$q AND id NOT IN
  (SELECT id FROM question_history WHERE question_id=$q ORDER BY id DESC LIMIT $n)", ("$q", questionId), ("$n", HistoryLimit)))
                    trim.ExecuteNonQuery();
            }
        }

        /// <summary>Newest first.</summary>
        public IReadOnlyList<HistoryRecord> GetHistory(string questionId)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT id,question_id,saved_at,action,json FROM question_history WHERE question_id=$q ORDER BY id DESC", ("$q", questionId));
                using var r = cmd.ExecuteReader();
                var list = new List<HistoryRecord>();
                while (r.Read())
                    list.Add(new HistoryRecord
                    {
                        Id = r.GetInt64(0),
                        QuestionId = r.GetString(1),
                        SavedUtc = P(r.GetString(2)),
                        Action = r.GetString(3),
                        Json = r.IsDBNull(4) ? null : r.GetString(4),
                    });
                return list;
            }
        }
    }
}
