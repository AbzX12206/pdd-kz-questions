using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PddTest.Core.Common;
using PddTest.Core.Storage;

namespace PddTest.Core.Media
{
    public enum MediaImportStatus
    {
        Imported,
        Duplicate,
        NotFound,
        TooLarge,
        UnsupportedFormat,
        UnsupportedVideo,
        WebpUnavailable,
        BadContent,
        Error,
    }

    public sealed class MediaImportResult
    {
        public MediaImportResult(MediaImportStatus status, string sourceName, MediaItem? item = null, string detail = "")
        {
            Status = status;
            SourceName = sourceName;
            Item = item;
            Detail = detail;
        }

        public MediaImportStatus Status { get; }

        /// <summary>File name only (no folders).</summary>
        public string SourceName { get; }

        public MediaItem? Item { get; }
        public string Detail { get; }
        public bool HasItem => Item != null;
    }

    /// <summary>Image work that needs the UI toolkit (WPF decoders). Implemented in the app; a fake in tests.</summary>
    public interface IImageProcessor
    {
        /// <summary>Decodes the image and writes a small JPEG thumbnail. Returns the full image size, or null if it cannot be decoded.</summary>
        (int width, int height)? CreateThumbnail(string imagePath, string thumbPath, int maxWidth);

        bool CanDecodeWebp { get; }
    }

    public sealed class QuestionMediaEntry
    {
        public QuestionMediaEntry(QuestionMediaLink link, MediaItem item, string path)
        {
            Link = link;
            Item = item;
            Path = path;
        }

        public QuestionMediaLink Link { get; }
        public MediaItem Item { get; }
        public string Path { get; }
    }

    /// <summary>
    /// Imports user photos and videos into %APPDATA%\PDDTest\media under their SHA-256 name, keeps thumbnails,
    /// links media to questions and keeps media_index.json as a second copy of the links.
    /// The source file is only read, never changed.
    /// </summary>
    public sealed class MediaLibrary
    {
        public const int ThumbWidth = 320;
        private readonly AppPaths _paths;
        private readonly ProgressStore _store;
        private readonly IImageProcessor _images;
        private readonly ILog _log;

        public MediaLibrary(AppPaths paths, ProgressStore store, IImageProcessor images, ILog log)
        {
            _paths = paths;
            _store = store;
            _images = images;
            _log = log;
            Directory.CreateDirectory(paths.MediaDir);
            Directory.CreateDirectory(paths.ThumbsDir);
        }

        public ProgressStore Store => _store;

        public event EventHandler? Changed;

        public string PathOf(MediaItem item) => SafePath.Combine(_paths.MediaDir, item.FileName);

        public string ThumbPathOf(MediaItem item) => SafePath.Combine(_paths.ThumbsDir, item.Sha256 + ".jpg");

        public MediaImportResult Import(string sourcePath, long maxBytes)
        {
            var name = SafePath.DisplayName(sourcePath);
            try
            {
                if (!File.Exists(sourcePath)) return new MediaImportResult(MediaImportStatus.NotFound, name);
                var kind = MediaFormats.KindOf(sourcePath);
                if (kind == null)
                    return new MediaImportResult(MediaFormats.IsUnsupportedVideo(sourcePath) ? MediaImportStatus.UnsupportedVideo : MediaImportStatus.UnsupportedFormat, name);
                var ext = MediaFormats.NormalizeExt(sourcePath);
                if (ext == ".webp" && !_images.CanDecodeWebp) return new MediaImportResult(MediaImportStatus.WebpUnavailable, name);

                var size = new FileInfo(sourcePath).Length;
                if (size > maxBytes) return new MediaImportResult(MediaImportStatus.TooLarge, name, detail: size.ToString());
                if (size == 0) return new MediaImportResult(MediaImportStatus.BadContent, name, detail: "empty");

                using var src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
                return ImportStream(src, name, ext, kind.Value, maxBytes, expectedSha: null);
            }
            catch (UnauthorizedAccessException ex)
            {
                _log.Error("Media import: access denied", ex);
                return new MediaImportResult(MediaImportStatus.Error, name, detail: ex.Message);
            }
            catch (IOException ex)
            {
                _log.Error("Media import: IO error", ex);
                return new MediaImportResult(MediaImportStatus.Error, name, detail: ex.Message);
            }
        }

        /// <summary>Copies the stream into the media folder while hashing it; one pass over the data.</summary>
        internal MediaImportResult ImportStream(Stream src, string displayName, string ext, MediaKind kind, long maxBytes, string? expectedSha)
        {
            var head = new byte[16];
            var tmp = Path.Combine(_paths.MediaDir, ".import-" + Guid.NewGuid().ToString("N") + ".tmp");
            string sha;
            long total = 0;
            try
            {
                using (var hash = SHA256.Create())
                using (var dst = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920))
                {
                    var buf = new byte[81920];
                    int n;
                    int headLen = 0;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        total += n;
                        if (total > maxBytes)
                            return Fail(MediaImportStatus.TooLarge, total.ToString());
                        if (headLen < head.Length)
                        {
                            int take = Math.Min(head.Length - headLen, n);
                            Array.Copy(buf, 0, head, headLen, take);
                            headLen += take;
                        }
                        hash.TransformBlock(buf, 0, n, null, 0);
                        dst.Write(buf, 0, n);
                    }
                    hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    sha = ToHex(hash.Hash!);
                    if (total == 0) return Fail(MediaImportStatus.BadContent, "empty");
                    if (!MediaFormats.HeaderMatches(ext, head, headLen)) return Fail(MediaImportStatus.BadContent, "header");
                }

                if (expectedSha != null && !string.Equals(expectedSha, sha, StringComparison.OrdinalIgnoreCase))
                    return Fail(MediaImportStatus.BadContent, "sha256 mismatch");

                var existing = _store.FindMediaBySha(sha);
                if (existing != null)
                {
                    // Restore the file if it went missing from the folder.
                    var existingPath = PathOf(existing);
                    if (!File.Exists(existingPath)) File.Move(tmp, existingPath);
                    else File.Delete(tmp);
                    return new MediaImportResult(MediaImportStatus.Duplicate, displayName, existing);
                }

                var item = new MediaItem
                {
                    Sha256 = sha,
                    Kind = kind,
                    Ext = ext,
                    OriginalName = displayName,
                    Size = total,
                    AddedAtUtc = DateTime.UtcNow,
                };
                var dest = PathOf(item);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);

                if (kind == MediaKind.Image)
                {
                    var size = _images.CreateThumbnail(dest, ThumbPathOf(item), ThumbWidth);
                    if (size == null)
                    {
                        TryDelete(dest);
                        TryDelete(ThumbPathOf(item));
                        return new MediaImportResult(ext == ".webp" ? MediaImportStatus.WebpUnavailable : MediaImportStatus.BadContent, displayName, detail: "decode");
                    }
                    item.Width = size.Value.width;
                    item.Height = size.Value.height;
                }

                _store.AddMedia(item);
                _log.Info("Media imported: " + item.Kind + " " + item.Size + " bytes");
                return new MediaImportResult(MediaImportStatus.Imported, displayName, item);
            }
            finally
            {
                TryDelete(tmp);
            }

            MediaImportResult Fail(MediaImportStatus status, string detail)
                => new MediaImportResult(status, displayName, detail: detail);
        }

        public IReadOnlyList<QuestionMediaEntry> GetForQuestion(string questionId)
        {
            var result = new List<QuestionMediaEntry>();
            foreach (var link in _store.GetLinks(questionId))
            {
                var item = _store.GetMedia(link.MediaId);
                if (item == null) continue;
                var path = PathOf(item);
                if (!File.Exists(path)) continue;
                result.Add(new QuestionMediaEntry(link, item, path));
            }
            return result;
        }

        public bool Link(string questionId, long mediaId, string caption = "")
        {
            var added = _store.LinkMedia(questionId, mediaId, caption);
            if (added) OnChanged();
            return added;
        }

        public void Unlink(string questionId, long mediaId)
        {
            _store.UnlinkMedia(questionId, mediaId);
            OnChanged();
        }

        public void SetCaption(string questionId, long mediaId, string caption)
        {
            _store.SetCaption(questionId, mediaId, caption);
            OnChanged();
        }

        public void Reorder(string questionId, IReadOnlyList<long> mediaIds)
        {
            _store.SetMediaOrder(questionId, mediaIds);
            OnChanged();
        }

        /// <summary>Deletes media from the library together with its links, file and thumbnail.</summary>
        public void Delete(long mediaId)
        {
            var item = _store.GetMedia(mediaId);
            _store.DeleteMedia(mediaId);
            if (item != null)
            {
                TryDelete(PathOf(item));
                TryDelete(ThumbPathOf(item));
            }
            OnChanged();
        }

        // ---------- media_index.json ----------

        public MediaIndex BuildIndex(IEnumerable<long>? onlyMedia = null)
        {
            var media = _store.GetAllMedia();
            if (onlyMedia != null)
            {
                var set = new HashSet<long>(onlyMedia);
                media = media.Where(m => set.Contains(m.Id)).ToList();
            }
            var byId = media.ToDictionary(m => m.Id);
            return new MediaIndex
            {
                Version = 1,
                Media = media.Select(m => new MediaIndexItem
                {
                    Sha256 = m.Sha256,
                    Kind = m.Kind == MediaKind.Video ? "video" : "image",
                    Ext = m.Ext,
                    OriginalName = m.OriginalName,
                    Size = m.Size,
                    DurationMs = m.DurationMs,
                    Width = m.Width,
                    Height = m.Height,
                }).ToList(),
                Links = _store.GetAllLinks()
                    .Where(l => byId.ContainsKey(l.MediaId))
                    .Select(l => new MediaIndexLink { QuestionId = l.QuestionId, Sha256 = byId[l.MediaId].Sha256, Position = l.Position, Caption = l.Caption })
                    .ToList(),
            };
        }

        /// <summary>Writes media_index.json (a backup of the links) atomically.</summary>
        public void WriteIndex()
        {
            try
            {
                var json = JsonSerializer.Serialize(BuildIndex(), Json.Indented);
                var tmp = _paths.MediaIndex + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_paths.MediaIndex)) File.Delete(_paths.MediaIndex);
                File.Move(tmp, _paths.MediaIndex);
            }
            catch (Exception ex)
            {
                _log.Error("Could not write media_index.json", ex);
            }
        }

        /// <summary>
        /// After the database had to be recreated, restores media rows and links from media_index.json
        /// for files that are still in the media folder. Returns the number of links restored.
        /// </summary>
        public int RestoreFromIndex()
        {
            if (!File.Exists(_paths.MediaIndex)) return 0;
            MediaIndex? index;
            try { index = JsonSerializer.Deserialize<MediaIndex>(File.ReadAllText(_paths.MediaIndex), Json.Options); }
            catch (Exception ex)
            {
                _log.Error("media_index.json is not readable", ex);
                return 0;
            }
            return index == null ? 0 : ApplyIndex(index, sha => File.Exists(SafePath.Combine(_paths.MediaDir, sha.FileName)));
        }

        internal int ApplyIndex(MediaIndex index, Func<MediaIndexItem, bool> fileAvailable)
        {
            var idBySha = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in index.Media ?? new List<MediaIndexItem>())
            {
                if (!m.IsValid() || !fileAvailable(m)) continue;
                var existing = _store.FindMediaBySha(m.Sha256);
                if (existing != null)
                {
                    idBySha[m.Sha256] = existing.Id;
                    continue;
                }
                var item = m.ToItem();
                _store.AddMedia(item);
                idBySha[m.Sha256] = item.Id;
                if (item.Kind == MediaKind.Image && !File.Exists(ThumbPathOf(item)))
                    _images.CreateThumbnail(PathOf(item), ThumbPathOf(item), ThumbWidth);
            }

            int links = 0;
            foreach (var l in (index.Links ?? new List<MediaIndexLink>()).OrderBy(l => l.Position))
            {
                if (string.IsNullOrWhiteSpace(l.QuestionId) || l.Sha256 == null || !idBySha.TryGetValue(l.Sha256, out var mediaId)) continue;
                if (_store.LinkMedia(l.QuestionId!, mediaId, l.Caption ?? "")) links++;
            }
            if (links > 0) OnChanged();
            return links;
        }

        internal void OnChanged()
        {
            WriteIndex();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        internal string MediaDir => _paths.MediaDir;

        internal static string ToHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
