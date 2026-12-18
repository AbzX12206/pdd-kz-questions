using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using PddTest.Core.Questions;
using PddTest.Core.Storage;

namespace PddTest.Core.Media
{
    public enum BulkMatchKind
    {
        QuestionId,
        SignCode,
    }

    public sealed class BulkPlanItem
    {
        public BulkPlanItem(string sourcePath, BulkMatchKind kind, string key, int position, IReadOnlyList<string> questionIds)
        {
            SourcePath = sourcePath;
            FileName = Path.GetFileName(sourcePath);
            Kind = kind;
            Key = key;
            Position = position;
            QuestionIds = questionIds;
        }

        public string SourcePath { get; }
        public string FileName { get; }
        public BulkMatchKind Kind { get; }

        /// <summary>Question id or sign code taken from the file name.</summary>
        public string Key { get; }

        /// <summary>1 for "q0123.png", 2 for "q0123_2.jpg".</summary>
        public int Position { get; }

        public IReadOnlyList<string> QuestionIds { get; }
    }

    public enum BulkSkipReason
    {
        NotMedia,
        NoMatchingQuestion,
        NoQuestionWithSign,
    }

    public sealed class BulkSkipped
    {
        public BulkSkipped(string fileName, BulkSkipReason reason)
        {
            FileName = fileName;
            Reason = reason;
        }

        public string FileName { get; }
        public BulkSkipReason Reason { get; }
    }

    /// <summary>Preview of a folder import: which file goes to which questions.</summary>
    public sealed class BulkPlan
    {
        public BulkPlan(IReadOnlyList<BulkPlanItem> items, IReadOnlyList<BulkSkipped> skipped)
        {
            Items = items;
            Skipped = skipped;
        }

        public IReadOnlyList<BulkPlanItem> Items { get; }
        public IReadOnlyList<BulkSkipped> Skipped { get; }
        public int FileCount => Items.Count;
        public int LinkCount => Items.Sum(i => i.QuestionIds.Count);
        public int QuestionCount => Items.SelectMany(i => i.QuestionIds).Distinct(StringComparer.Ordinal).Count();
    }

    /// <summary>Record of what one bulk import did, so it can be undone.</summary>
    public sealed class BulkUndo
    {
        public List<(string questionId, long mediaId)> Links { get; } = new List<(string, long)>();
        public List<long> NewMedia { get; } = new List<long>();
    }

    public sealed class BulkApplyResult
    {
        public BulkApplyResult(BulkUndo undo, int imported, int duplicates, int links, IReadOnlyList<MediaImportResult> failed)
        {
            Undo = undo;
            Imported = imported;
            Duplicates = duplicates;
            Links = links;
            Failed = failed;
        }

        public BulkUndo Undo { get; }
        public int Imported { get; }
        public int Duplicates { get; }
        public int Links { get; }
        public IReadOnlyList<MediaImportResult> Failed { get; }
    }

    /// <summary>
    /// Folder import by file name: "&lt;id&gt;.png", "&lt;id&gt;_2.jpg" for a question id;
    /// "sign_3.24.png" for every question whose sign_codes contain 3.24.
    /// </summary>
    public static class BulkImport
    {
        private static readonly Regex SignName = new Regex(@"^sign[_\-](?<code>\d+(?:\.\d+)*)(?:_(?<n>\d+))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Suffix = new Regex(@"^(?<id>.+)_(?<n>\d{1,3})$", RegexOptions.CultureInvariant);

        public static BulkPlan Plan(IEnumerable<string> files, QuestionBank bank)
        {
            var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var q in bank.Questions) ids[q.Id] = q.Id;
            var bySign = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var q in bank.Questions)
                foreach (var code in q.SignCodes)
                {
                    if (!bySign.TryGetValue(code, out var list)) bySign[code] = list = new List<string>();
                    list.Add(q.Id);
                }

            var items = new List<BulkPlanItem>();
            var skipped = new List<BulkSkipped>();
            foreach (var file in files.OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(file);
                if (MediaFormats.KindOf(file) == null)
                {
                    skipped.Add(new BulkSkipped(name, BulkSkipReason.NotMedia));
                    continue;
                }

                var parsed = Parse(Path.GetFileNameWithoutExtension(file), ids);
                if (parsed == null)
                {
                    skipped.Add(new BulkSkipped(name, BulkSkipReason.NoMatchingQuestion));
                    continue;
                }

                var (kind, key, pos) = parsed.Value;
                if (kind == BulkMatchKind.QuestionId)
                {
                    items.Add(new BulkPlanItem(file, kind, key, pos, new[] { key }));
                }
                else if (bySign.TryGetValue(key, out var qs))
                {
                    items.Add(new BulkPlanItem(file, kind, key, pos, qs));
                }
                else
                {
                    skipped.Add(new BulkSkipped(name, BulkSkipReason.NoQuestionWithSign));
                }
            }
            return new BulkPlan(items, skipped);
        }

        /// <summary>Parses a file name (without extension). Returns null when it names no question.</summary>
        public static (BulkMatchKind kind, string key, int position)? Parse(string stem, IReadOnlyDictionary<string, string> idsCaseInsensitive)
        {
            stem = stem.Trim();
            var sign = SignName.Match(stem);
            if (sign.Success)
            {
                int n = sign.Groups["n"].Success ? int.Parse(sign.Groups["n"].Value) : 1;
                return (BulkMatchKind.SignCode, sign.Groups["code"].Value, Math.Max(1, n));
            }

            if (idsCaseInsensitive.TryGetValue(stem, out var exact))
                return (BulkMatchKind.QuestionId, exact, 1);

            var m = Suffix.Match(stem);
            if (m.Success && idsCaseInsensitive.TryGetValue(m.Groups["id"].Value, out var id))
                return (BulkMatchKind.QuestionId, id, Math.Max(1, int.Parse(m.Groups["n"].Value)));

            return null;
        }

        /// <summary>Imports the files and links them in position order. Safe to cancel; returns what was done.</summary>
        public static BulkApplyResult Apply(MediaLibrary library, BulkPlan plan, long maxBytes, IProgress<int>? progress = null, CancellationToken ct = default)
        {
            var undo = new BulkUndo();
            var failed = new List<MediaImportResult>();
            int imported = 0, duplicates = 0, links = 0, done = 0;

            foreach (var item in plan.Items.OrderBy(i => i.Key, StringComparer.Ordinal).ThenBy(i => i.Position))
            {
                if (ct.IsCancellationRequested) break;
                var res = library.Import(item.SourcePath, maxBytes);
                if (res.Item == null)
                {
                    failed.Add(res);
                }
                else
                {
                    if (res.Status == MediaImportStatus.Imported)
                    {
                        imported++;
                        undo.NewMedia.Add(res.Item.Id);
                    }
                    else
                    {
                        duplicates++;
                    }
                    foreach (var qid in item.QuestionIds)
                    {
                        if (library.Store.LinkMedia(qid, res.Item.Id))
                        {
                            undo.Links.Add((qid, res.Item.Id));
                            links++;
                        }
                    }
                }
                progress?.Report(++done);
            }

            library.OnChanged();
            return new BulkApplyResult(undo, imported, duplicates, links, failed);
        }

        /// <summary>Removes the links the import created and the media it added (unless linked elsewhere since).</summary>
        public static void Undo(MediaLibrary library, BulkUndo undo)
        {
            foreach (var (qid, mediaId) in undo.Links)
                library.Store.UnlinkMedia(qid, mediaId);
            foreach (var mediaId in undo.NewMedia)
            {
                if (library.Store.CountLinks(mediaId) == 0)
                    library.Delete(mediaId);
            }
            library.OnChanged();
        }
    }
}
