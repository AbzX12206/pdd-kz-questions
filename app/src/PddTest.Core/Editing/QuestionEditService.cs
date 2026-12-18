using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PddTest.Core.Common;
using PddTest.Core.Questions;
using PddTest.Core.Storage;

namespace PddTest.Core.Editing
{
    public sealed class HistoryEntry
    {
        public HistoryEntry(DateTime savedUtc, string action, QuestionDraft? draft)
        {
            SavedUtc = savedUtc;
            Action = action;
            Draft = draft;
        }

        public DateTime SavedUtc { get; }
        public string Action { get; }

        /// <summary>The question after the action; null for revert and delete.</summary>
        public QuestionDraft? Draft { get; }
    }

    public enum ImportAction
    {
        AddOwn,
        UpdateOwn,
        Override,
        Unchanged,
        Rejected,
    }

    public sealed class ImportItem
    {
        public ImportItem(string sourceId, string targetId, ImportAction action, QuestionDraft? draft, IReadOnlyList<ValidationIssue> issues)
        {
            SourceId = sourceId;
            TargetId = targetId;
            Action = action;
            Draft = draft;
            Issues = issues;
        }

        /// <summary>Id in the file.</summary>
        public string SourceId { get; }

        /// <summary>Id it gets here (own questions that clash or have a foreign id get a new user-NNNN id).</summary>
        public string TargetId { get; }

        public ImportAction Action { get; }
        public QuestionDraft? Draft { get; }
        public IReadOnlyList<ValidationIssue> Issues { get; }
    }

    public sealed class ImportPreview
    {
        public ImportPreview(IReadOnlyList<ImportItem> items, IReadOnlyList<string> hide, string failure)
        {
            Items = items;
            Hide = hide;
            Failure = failure;
        }

        public IReadOnlyList<ImportItem> Items { get; }

        /// <summary>Ids from "hidden_ids" that exist here.</summary>
        public IReadOnlyList<string> Hide { get; }

        /// <summary>Not empty when the file could not be read at all.</summary>
        public string Failure { get; }

        public bool CanApply => Failure.Length == 0 && (Items.Any(i => i.Action != ImportAction.Rejected && i.Action != ImportAction.Unchanged) || Hide.Count > 0);
        public int Count(ImportAction a) => Items.Count(i => i.Action == a);
    }

    /// <summary>
    /// The user's changes to questions. Stored in progress.db (question_edits, question_hidden, question_history)
    /// with a copy in user_questions.json; the source questions.json is never written.
    /// </summary>
    public sealed class QuestionEditService
    {
        public const string ModifiedKind = "modified";
        public const string OwnKind = "own";
        public const string ExportOriginOverride = "original";
        public const string ExportOriginOwn = "user";

        private readonly ProgressStore _store;
        private readonly string _backupPath;
        private readonly IClock _clock;
        private readonly ILog _log;

        public QuestionEditService(ProgressStore store, string backupPath, IClock clock, ILog log)
        {
            _store = store;
            _backupPath = backupPath;
            _clock = clock;
            _log = log;
        }

        public string BackupPath => _backupPath;

        // ---------- loading ----------

        public MergeResult Merge(QuestionBank source)
        {
            RestoreBackupIfEmpty();
            return QuestionMerger.Merge(source, LoadEdits(), _store.GetHidden());
        }

        public IReadOnlyList<QuestionEdit> LoadEdits()
        {
            var list = new List<QuestionEdit>();
            foreach (var r in _store.GetEdits())
            {
                var draft = QuestionDraft.FromJson(r.Json);
                if (draft == null)
                {
                    _log.Warn("Stored question edit could not be read: " + r.QuestionId);
                    continue;
                }
                draft.Id = r.QuestionId;
                var kind = r.Kind == OwnKind ? EditKind.Own : EditKind.Modified;
                list.Add(new QuestionEdit(r.QuestionId, kind, draft, r.BaseFingerprint, r.BaseJson == null ? null : QuestionDraft.FromJson(r.BaseJson), r.CreatedUtc, r.UpdatedUtc));
            }
            return list;
        }

        // ---------- changes ----------

        /// <summary>Next free id for an own question: user-0001, user-0002, …</summary>
        public string NextOwnId(MergeResult current)
        {
            int max = 0;
            foreach (var id in current.Edits.Keys.Concat(current.All.Questions.Select(q => q.Id)))
            {
                if (!QuestionEdit.IsOwnId(id)) continue;
                if (int.TryParse(id.Substring(QuestionEdit.OwnPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                    max = Math.Max(max, n);
            }
            if (int.TryParse(_store.GetSetting("editor.last_own_id"), NumberStyles.None, CultureInfo.InvariantCulture, out var last))
                max = Math.Max(max, last); // never reuse the id of a deleted own question
            return QuestionEdit.OwnPrefix + (max + 1).ToString("0000", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Saves a draft without errors. A source question saved back to its original content loses its override.
        /// Edited text is no longer checked by a native speaker: native_reviewed becomes false.
        /// </summary>
        public EditKind Save(QuestionDraft draft, MergeResult current, string action = "save")
        {
            var now = _clock.UtcNow;
            var d = draft.Clone();
            var source = current.Source.Find(d.Id);
            current.Edits.TryGetValue(d.Id, out var existing);
            EditKind kind;
            if (source != null)
            {
                var baseDraft = QuestionDraft.From(source);
                if (d.SameContent(baseDraft))
                {
                    if (existing != null) Revert(d.Id);
                    return EditKind.None;
                }
                d.NativeReviewed = false;
                d.Status = string.IsNullOrEmpty(d.Status) ? source.Status : d.Status;
                // A pending conflict stays pending: keep the fingerprint of the version the user edited.
                string fp = existing?.BaseFingerprint ?? baseDraft.Fingerprint();
                var baseJson = existing?.BaseDraft?.ToJson(ExportOriginOverride) ?? baseDraft.ToJson(ExportOriginOverride);
                _store.UpsertEdit(new EditRecord
                {
                    QuestionId = d.Id, Kind = ModifiedKind, Json = d.ToJson(ExportOriginOverride), BaseFingerprint = fp, BaseJson = baseJson,
                    CreatedUtc = existing?.CreatedUtc ?? now, UpdatedUtc = now,
                });
                kind = EditKind.Modified;
            }
            else
            {
                if (string.IsNullOrEmpty(d.Id) || !QuestionEdit.IsOwnId(d.Id)) d.Id = NextOwnId(current);
                d.NativeReviewed = false;
                if (string.IsNullOrEmpty(d.Status)) d.Status = "ok";
                if (string.IsNullOrEmpty(d.PddEdition)) d.PddEdition = current.Source.PddEdition;
                _store.UpsertEdit(new EditRecord
                {
                    QuestionId = d.Id, Kind = OwnKind, Json = d.ToJson(ExportOriginOwn), BaseFingerprint = "", BaseJson = null,
                    CreatedUtc = existing?.CreatedUtc ?? now, UpdatedUtc = now,
                });
                RememberOwnId(d.Id);
                kind = EditKind.Own;
            }
            draft.Id = d.Id;
            _store.AddHistory(d.Id, now, action, d.ToJson(kind == EditKind.Own ? ExportOriginOwn : ExportOriginOverride));
            WriteBackup();
            return kind;
        }

        /// <summary>"Түпнұсқаға қайтару": removes the override, the source version is used again.</summary>
        public void Revert(string id)
        {
            _store.DeleteEdit(id);
            _store.AddHistory(id, _clock.UtcNow, "revert", null);
            WriteBackup();
        }

        /// <summary>"Жою": only own questions can be deleted.</summary>
        public bool Delete(string id, MergeResult current)
        {
            if (current.KindOf(id) != EditKind.Own && !(current.Edits.TryGetValue(id, out var e) && e.Kind == EditKind.Own)) return false;
            _store.DeleteEdit(id);
            _store.SetHidden(id, false);
            _store.AddHistory(id, _clock.UtcNow, "delete", null);
            WriteBackup();
            return true;
        }

        public void SetHidden(string id, bool hidden)
        {
            _store.SetHidden(id, hidden);
            _store.AddHistory(id, _clock.UtcNow, hidden ? "hide" : "show", null);
            WriteBackup();
        }

        /// <summary>Keep mine: the edit now refers to the new source version. Take new: the override is removed.</summary>
        public void ResolveConflict(EditConflict conflict, bool keepMine)
        {
            var now = _clock.UtcNow;
            if (keepMine)
            {
                var newBase = QuestionDraft.From(conflict.NewBase);
                _store.UpsertEdit(new EditRecord
                {
                    QuestionId = conflict.Id, Kind = ModifiedKind, Json = conflict.Edit.Draft.ToJson(ExportOriginOverride),
                    BaseFingerprint = newBase.Fingerprint(), BaseJson = newBase.ToJson(ExportOriginOverride),
                    CreatedUtc = conflict.Edit.CreatedUtc, UpdatedUtc = now,
                });
                _store.AddHistory(conflict.Id, now, "conflict_keep", conflict.Edit.Draft.ToJson(ExportOriginOverride));
            }
            else
            {
                _store.DeleteEdit(conflict.Id);
                _store.AddHistory(conflict.Id, now, "conflict_take", null);
            }
            WriteBackup();
        }

        /// <summary>Newest first, at most <see cref="ProgressStore.HistoryLimit"/>.</summary>
        public IReadOnlyList<HistoryEntry> History(string id)
            => _store.GetHistory(id).Select(h => new HistoryEntry(h.SavedUtc, h.Action, h.Json == null ? null : QuestionDraft.FromJson(h.Json))).ToList();

        private void RememberOwnId(string id)
        {
            if (!int.TryParse(id.Substring(QuestionEdit.OwnPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return;
            int.TryParse(_store.GetSetting("editor.last_own_id"), NumberStyles.None, CultureInfo.InvariantCulture, out var last);
            if (n > last) _store.SetSetting("editor.last_own_id", n.ToString(CultureInfo.InvariantCulture));
        }

        // ---------- export / import (questions.json schema) ----------

        /// <summary>
        /// Changed and own questions in the questions.json schema (top-level "questions" array), so they can go to the
        /// repository in a pull request. Hidden ids are listed in "hidden_ids" (the loader and validate.py ignore it).
        /// </summary>
        public string Export(MergeResult current)
        {
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, QuestionDraft.WriterOptions))
            {
                var edits = current.Edits.Values.Where(e => e.Kind == EditKind.Own || current.Source.Contains(e.Id)).OrderBy(e => e.Kind).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
                w.WriteStartObject();
                w.WriteNumber("schema_version", 1);
                w.WriteString("lang", "kk");
                w.WriteString("pdd_edition", current.Source.PddEdition);
                w.WriteString("exported_at", _clock.UtcNow.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                w.WriteNumber("count", edits.Count);
                w.WriteStartArray("hidden_ids");
                foreach (var id in current.Hidden.OrderBy(x => x, StringComparer.Ordinal)) w.WriteStringValue(id);
                w.WriteEndArray();
                w.WriteStartArray("questions");
                foreach (var e in edits) e.Draft.WriteJson(w, e.Kind == EditKind.Own ? ExportOriginOwn : ExportOriginOverride);
                w.WriteEndArray();
                w.WriteEndObject();
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        public ImportPreview PreviewImport(string json, MergeResult current, QuestionValidator validator)
        {
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            }
            catch (JsonException ex)
            {
                return new ImportPreview(Array.Empty<ImportItem>(), Array.Empty<string>(), ex.Message);
            }
            using (doc)
            {
                var root = doc.RootElement;
                JsonElement array;
                if (root.ValueKind == JsonValueKind.Array) array = root;
                else if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("questions", out array) || array.ValueKind != JsonValueKind.Array)
                    return new ImportPreview(Array.Empty<ImportItem>(), Array.Empty<string>(), "questions");

                var items = new List<ImportItem>();
                var taken = new HashSet<string>(current.All.Questions.Select(q => q.Id).Concat(current.Edits.Keys), StringComparer.Ordinal);
                int nextOwn = int.Parse(NextOwnId(current).Substring(QuestionEdit.OwnPrefix.Length), CultureInfo.InvariantCulture);
                var seenInFile = new HashSet<string>(StringComparer.Ordinal);
                foreach (var el in array.EnumerateArray())
                {
                    var d = QuestionDraft.FromElement(el);
                    var srcId = d?.Id ?? "";
                    if (d == null || srcId.Length == 0 || !seenInFile.Add(srcId))
                    {
                        items.Add(new ImportItem(srcId, "", ImportAction.Rejected, d, Array.Empty<ValidationIssue>()));
                        continue;
                    }
                    var source = current.Source.Find(srcId);
                    var issues = validator.Validate(d, source, null);
                    if (QuestionValidator.HasErrors(issues))
                    {
                        items.Add(new ImportItem(srcId, "", ImportAction.Rejected, d, issues));
                        continue;
                    }
                    if (source != null)
                    {
                        var currentVersion = current.All.Find(srcId);
                        bool same = currentVersion != null && QuestionDraft.From(currentVersion).SameContent(d);
                        items.Add(new ImportItem(srcId, srcId, same ? ImportAction.Unchanged : ImportAction.Override, d, issues));
                    }
                    else if (QuestionEdit.IsOwnId(srcId) && current.Edits.TryGetValue(srcId, out var own) && own.Kind == EditKind.Own)
                    {
                        bool same = own.Draft.SameContent(d);
                        items.Add(new ImportItem(srcId, srcId, same ? ImportAction.Unchanged : ImportAction.UpdateOwn, d, issues));
                    }
                    else
                    {
                        // A new own question: keep a free user-NNNN id, otherwise give it a new one.
                        string target = QuestionEdit.IsOwnId(srcId) && !taken.Contains(srcId)
                            ? srcId
                            : QuestionEdit.OwnPrefix + (nextOwn++).ToString("0000", CultureInfo.InvariantCulture);
                        while (taken.Contains(target)) target = QuestionEdit.OwnPrefix + (nextOwn++).ToString("0000", CultureInfo.InvariantCulture);
                        taken.Add(target);
                        items.Add(new ImportItem(srcId, target, ImportAction.AddOwn, d, issues));
                    }
                }

                var hide = new List<string>();
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("hidden_ids", out var h) && h.ValueKind == JsonValueKind.Array)
                    foreach (var x in h.EnumerateArray())
                        if (x.ValueKind == JsonValueKind.String && current.All.Contains(x.GetString()!) && !current.IsHidden(x.GetString()!))
                            hide.Add(x.GetString()!);
                return new ImportPreview(items, hide, "");
            }
        }

        /// <summary>Applies the accepted items of a preview made from the same state. Returns the number of changed questions.</summary>
        public int ApplyImport(ImportPreview preview, MergeResult current)
        {
            int n = 0;
            foreach (var item in preview.Items)
            {
                if (item.Draft == null || item.Action == ImportAction.Rejected || item.Action == ImportAction.Unchanged) continue;
                var d = item.Draft.Clone();
                d.Id = item.TargetId;
                Save(d, current, "import");
                n++;
            }
            foreach (var id in preview.Hide) _store.SetHidden(id, true);
            WriteBackup();
            return n;
        }

        // ---------- user_questions.json (copy of the tables) ----------

        public void WriteBackup()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_backupPath))!);
                var tmp = _backupPath + ".tmp";
                using (var fs = File.Create(tmp))
                using (var w = new Utf8JsonWriter(fs, QuestionDraft.WriterOptions))
                {
                    w.WriteStartObject();
                    w.WriteNumber("version", 1);
                    w.WriteString("saved_at", ProgressStore.D(_clock.UtcNow));
                    w.WriteStartArray("edits");
                    foreach (var r in _store.GetEdits())
                    {
                        w.WriteStartObject();
                        w.WriteString("id", r.QuestionId);
                        w.WriteString("kind", r.Kind);
                        w.WriteString("created_at", ProgressStore.D(r.CreatedUtc));
                        w.WriteString("updated_at", ProgressStore.D(r.UpdatedUtc));
                        w.WriteString("base_fingerprint", r.BaseFingerprint);
                        w.WritePropertyName("base");
                        if (r.BaseJson == null) w.WriteNullValue(); else using (var b = JsonDocument.Parse(r.BaseJson)) b.RootElement.WriteTo(w);
                        w.WritePropertyName("question");
                        using (var q = JsonDocument.Parse(r.Json)) q.RootElement.WriteTo(w);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteStartArray("hidden");
                    foreach (var id in _store.GetHidden().OrderBy(x => x, StringComparer.Ordinal)) w.WriteStringValue(id);
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                if (File.Exists(_backupPath)) File.Delete(_backupPath);
                File.Move(tmp, _backupPath);
            }
            catch (Exception ex)
            {
                _log.Error("Could not write user_questions.json", ex);
            }
        }

        /// <summary>After the database was re-created (damaged file, no backup), the edits come back from user_questions.json.</summary>
        public bool RestoreBackupIfEmpty()
        {
            if (!File.Exists(_backupPath) || _store.GetEdits().Count > 0 || _store.GetHidden().Count > 0) return false;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(_backupPath, Encoding.UTF8));
                var root = doc.RootElement;
                int n = 0;
                if (root.TryGetProperty("edits", out var edits) && edits.ValueKind == JsonValueKind.Array)
                {
                    foreach (var e in edits.EnumerateArray())
                    {
                        string S(string name) => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";
                        if (!e.TryGetProperty("question", out var q) || q.ValueKind != JsonValueKind.Object || S("id").Length == 0) continue;
                        DateTime T(string name) => DateTime.TryParse(S(name), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : _clock.UtcNow;
                        _store.UpsertEdit(new EditRecord
                        {
                            QuestionId = S("id"),
                            Kind = S("kind") == OwnKind ? OwnKind : ModifiedKind,
                            Json = q.GetRawText(),
                            BaseFingerprint = S("base_fingerprint"),
                            BaseJson = e.TryGetProperty("base", out var b) && b.ValueKind == JsonValueKind.Object ? b.GetRawText() : null,
                            CreatedUtc = T("created_at"),
                            UpdatedUtc = T("updated_at"),
                        });
                        if (QuestionEdit.IsOwnId(S("id"))) RememberOwnId(S("id"));
                        n++;
                    }
                }
                if (root.TryGetProperty("hidden", out var hidden) && hidden.ValueKind == JsonValueKind.Array)
                    foreach (var h in hidden.EnumerateArray())
                        if (h.ValueKind == JsonValueKind.String) { _store.SetHidden(h.GetString()!, true); n++; }
                if (n > 0) _log.Warn("Question edits restored from user_questions.json: " + n);
                return n > 0;
            }
            catch (Exception ex)
            {
                _log.Error("user_questions.json could not be read", ex);
                return false;
            }
        }
    }
}
