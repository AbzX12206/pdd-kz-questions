using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using PddTest.Core.Srs;

namespace PddTest.Core.Storage
{
    /// <summary>One answer in "Белгіні тап" (row of sign_answers).</summary>
    public sealed class SignAnswerRecord
    {
        public string ItemKey { get; set; } = "";
        public string Task { get; set; } = "";
        public string ChosenKey { get; set; } = "";
        public bool Correct { get; set; }
        public DateTime AnsweredAtUtc { get; set; }
    }

    public sealed partial class ProgressStore
    {
        // Leitner state of signs reuses QuestionState: QuestionId holds the item key ("sign:3.24").

        public void RecordSignAnswer(SignAnswerRecord a, QuestionState newState)
        {
            lock (_gate)
            {
                using var tx = _db.BeginTransaction();
                using (var cmd = Cmd("INSERT INTO sign_answers(item_key,task,chosen_key,correct,answered_at) VALUES($k,$t,$c,$ok,$at)",
                    ("$k", a.ItemKey), ("$t", a.Task), ("$c", a.ChosenKey), ("$ok", a.Correct ? 1 : 0), ("$at", D(a.AnsweredAtUtc))))
                {
                    cmd.Transaction = tx;
                    cmd.ExecuteNonQuery();
                }
                using (var cmd = Cmd(@"INSERT INTO sign_state(item_key,box,due,errors,corrects,last_at,last_correct) VALUES($q,$b,$d,$e,$c,$l,$lc)
ON CONFLICT(item_key) DO UPDATE SET box=excluded.box, due=excluded.due, errors=excluded.errors, corrects=excluded.corrects, last_at=excluded.last_at, last_correct=excluded.last_correct",
                    ("$q", newState.QuestionId), ("$b", newState.Box),
                    ("$d", newState.Due.HasValue ? newState.Due.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null),
                    ("$e", newState.Errors), ("$c", newState.Corrects),
                    ("$l", newState.LastAnsweredUtc.HasValue ? D(newState.LastAnsweredUtc.Value) : null),
                    ("$lc", newState.LastCorrect.HasValue ? (object)(newState.LastCorrect.Value ? 1 : 0) : null)))
                {
                    cmd.Transaction = tx;
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }

        public QuestionState? GetSignState(string itemKey)
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT * FROM sign_state WHERE item_key=$k", ("$k", itemKey));
                using var r = cmd.ExecuteReader();
                return r.Read() ? ReadSignState(r) : null;
            }
        }

        public IReadOnlyList<QuestionState> GetAllSignStates()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT * FROM sign_state");
                using var r = cmd.ExecuteReader();
                var list = new List<QuestionState>();
                while (r.Read()) list.Add(ReadSignState(r));
                return list;
            }
        }

        public IReadOnlyList<SignAnswerRecord> GetSignAnswers()
        {
            lock (_gate)
            {
                using var cmd = Cmd("SELECT item_key,task,chosen_key,correct,answered_at FROM sign_answers ORDER BY id");
                using var r = cmd.ExecuteReader();
                var list = new List<SignAnswerRecord>();
                while (r.Read())
                {
                    list.Add(new SignAnswerRecord
                    {
                        ItemKey = r.GetString(0),
                        Task = r.GetString(1),
                        ChosenKey = r.GetString(2),
                        Correct = r.GetInt32(3) != 0,
                        AnsweredAtUtc = P(r.GetString(4)),
                    });
                }
                return list;
            }
        }

        private static QuestionState ReadSignState(SqliteDataReader r) => new QuestionState
        {
            QuestionId = r.GetString(r.GetOrdinal("item_key")),
            Box = r.GetInt32(r.GetOrdinal("box")),
            Due = r.IsDBNull(r.GetOrdinal("due")) ? (DateTime?)null : DateTime.ParseExact(r.GetString(r.GetOrdinal("due")), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Errors = r.GetInt32(r.GetOrdinal("errors")),
            Corrects = r.GetInt32(r.GetOrdinal("corrects")),
            LastAnsweredUtc = r.IsDBNull(r.GetOrdinal("last_at")) ? (DateTime?)null : P(r.GetString(r.GetOrdinal("last_at"))),
            LastCorrect = r.IsDBNull(r.GetOrdinal("last_correct")) ? (bool?)null : r.GetInt32(r.GetOrdinal("last_correct")) != 0,
        };
    }
}
