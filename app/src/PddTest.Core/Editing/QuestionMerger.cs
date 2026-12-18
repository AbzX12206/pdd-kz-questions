using System;
using System.Collections.Generic;
using System.Linq;
using PddTest.Core.Questions;

namespace PddTest.Core.Editing
{
    public enum EditKind
    {
        /// <summary>From the source base, unchanged.</summary>
        None,

        /// <summary>A source-base question with the user's changes ("Өзгертілген").</summary>
        Modified,

        /// <summary>The user's own question, id user-NNNN ("Өз сұрағым").</summary>
        Own,
    }

    /// <summary>A stored change: an override of a source question or the user's own question.</summary>
    public sealed class QuestionEdit
    {
        public QuestionEdit(string id, EditKind kind, QuestionDraft draft, string baseFingerprint, QuestionDraft? baseDraft, DateTime createdUtc, DateTime updatedUtc)
        {
            if (kind == EditKind.None) throw new ArgumentException("An edit is Modified or Own.", nameof(kind));
            Id = id;
            Kind = kind;
            Draft = draft;
            BaseFingerprint = baseFingerprint ?? "";
            BaseDraft = baseDraft;
            CreatedUtc = createdUtc;
            UpdatedUtc = updatedUtc;
        }

        public string Id { get; }
        public EditKind Kind { get; }
        public QuestionDraft Draft { get; }

        /// <summary>Fingerprint of the source question when the edit was saved (or the conflict was resolved).</summary>
        public string BaseFingerprint { get; }

        /// <summary>The source question when the edit was saved, for "compare side by side".</summary>
        public QuestionDraft? BaseDraft { get; }

        public DateTime CreatedUtc { get; }
        public DateTime UpdatedUtc { get; }

        public const string OwnPrefix = "user-";
        public static bool IsOwnId(string id) => id.StartsWith(OwnPrefix, StringComparison.Ordinal);
    }

    /// <summary>The source question changed after the user edited it (base update). Until resolved, the edit wins.</summary>
    public sealed class EditConflict
    {
        public EditConflict(QuestionEdit edit, Question newBase)
        {
            Edit = edit;
            NewBase = newBase;
        }

        public QuestionEdit Edit { get; }
        public Question NewBase { get; }
        public string Id => Edit.Id;
    }

    public sealed class MergeResult
    {
        internal MergeResult(QuestionBank source, QuestionBank effective, QuestionBank all, Dictionary<string, EditKind> kinds,
            HashSet<string> hidden, List<EditConflict> conflicts, List<QuestionEdit> archived, Dictionary<string, QuestionEdit> edits)
        {
            Source = source;
            Bank = effective;
            All = all;
            Kinds = kinds;
            Hidden = hidden;
            Conflicts = conflicts;
            Archived = archived;
            Edits = edits;
        }

        /// <summary>The source base as loaded, never changed.</summary>
        public QuestionBank Source { get; }

        /// <summary>Source + overrides + own questions − hidden. Every mode uses this.</summary>
        public QuestionBank Bank { get; }

        /// <summary>Like <see cref="Bank"/> but with hidden questions (for the editor list).</summary>
        public QuestionBank All { get; }

        public IReadOnlyDictionary<string, EditKind> Kinds { get; }
        public IReadOnlyCollection<string> Hidden { get; }
        public IReadOnlyList<EditConflict> Conflicts { get; }

        /// <summary>Overrides whose id is no longer in the source base: kept, not used.</summary>
        public IReadOnlyList<QuestionEdit> Archived { get; }

        public IReadOnlyDictionary<string, QuestionEdit> Edits { get; }

        public EditKind KindOf(string id) => Kinds.TryGetValue(id, out var k) ? k : EditKind.None;
        public bool IsHidden(string id) => Hidden.Contains(id);
        public bool HasConflict(string id) => Conflicts.Any(c => c.Id == id);
    }

    public static class QuestionMerger
    {
        /// <summary>Source base + overrides by id + own questions − hidden.</summary>
        public static MergeResult Merge(QuestionBank source, IEnumerable<QuestionEdit> edits, IEnumerable<string> hidden)
        {
            var hiddenSet = new HashSet<string>(hidden ?? Array.Empty<string>(), StringComparer.Ordinal);
            var byId = new Dictionary<string, QuestionEdit>(StringComparer.Ordinal);
            foreach (var e in edits ?? Array.Empty<QuestionEdit>()) byId[e.Id] = e;

            var all = new List<Question>(source.Count + byId.Count);
            var kinds = new Dictionary<string, EditKind>(StringComparer.Ordinal);
            var conflicts = new List<EditConflict>();
            var archived = new List<QuestionEdit>();
            var used = new HashSet<string>(StringComparer.Ordinal);

            foreach (var q in source.Questions)
            {
                if (byId.TryGetValue(q.Id, out var e) && e.Kind == EditKind.Modified)
                {
                    all.Add(e.Draft.ToQuestion());
                    kinds[q.Id] = EditKind.Modified;
                    used.Add(q.Id);
                    if (QuestionDraft.From(q).Fingerprint() != e.BaseFingerprint) conflicts.Add(new EditConflict(e, q));
                }
                else
                {
                    all.Add(q);
                }
            }
            foreach (var e in byId.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                if (used.Contains(e.Id)) continue;
                if (e.Kind == EditKind.Own && !source.Contains(e.Id))
                {
                    all.Add(e.Draft.ToQuestion());
                    kinds[e.Id] = EditKind.Own;
                }
                else if (e.Kind == EditKind.Modified)
                {
                    archived.Add(e);
                }
            }

            var allBank = new QuestionBank(all, source.PddEdition, source.SchemaVersion);
            var effective = hiddenSet.Count == 0 ? allBank
                : new QuestionBank(all.Where(q => !hiddenSet.Contains(q.Id)).ToList(), source.PddEdition, source.SchemaVersion);
            hiddenSet.IntersectWith(all.Select(q => q.Id));
            return new MergeResult(source, effective, allBank, kinds, hiddenSet, conflicts, archived, byId);
        }
    }
}
