using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using PddTest.Core.Common;
using PddTest.Core.Storage;

namespace PddTest.Core.Media
{
    public sealed class PackageImportResult
    {
        public int Imported { get; set; }
        public int Duplicates { get; set; }
        public int Links { get; set; }
        public int Skipped { get; set; }
        public bool InvalidPackage { get; set; }
    }

    /// <summary>
    /// "Медиа-пакет": a ZIP with media/&lt;sha256&gt;.&lt;ext&gt; files and media_index.json, for moving media to another computer.
    /// Import checks every entry name, size and hash; nothing is written outside the media folder.
    /// </summary>
    public static class MediaPackage
    {
        public const string IndexName = "media_index.json";

        public static int Export(MediaLibrary library, string zipPath, IEnumerable<long>? onlyMedia = null)
        {
            var index = library.BuildIndex(onlyMedia);
            var tmp = zipPath + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);
            using (var fs = new FileStream(tmp, FileMode.CreateNew))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var kept = new List<MediaIndexItem>();
                foreach (var m in index.Media)
                {
                    var src = SafePath.Combine(library.MediaDir, m.FileName);
                    if (!File.Exists(src)) continue;
                    // Media is already compressed; storing is faster and the same size.
                    var entry = zip.CreateEntry("media/" + m.FileName, CompressionLevel.NoCompression);
                    using (var es = entry.Open())
                    using (var input = File.OpenRead(src))
                        input.CopyTo(es);
                    kept.Add(m);
                }
                var keptSha = new HashSet<string>(kept.Select(k => k.Sha256), StringComparer.OrdinalIgnoreCase);
                index.Media = kept;
                index.Links = index.Links.Where(l => l.Sha256 != null && keptSha.Contains(l.Sha256)).ToList();
                var idx = zip.CreateEntry(IndexName, CompressionLevel.Optimal);
                using (var w = new StreamWriter(idx.Open(), new UTF8Encoding(false)))
                    w.Write(JsonSerializer.Serialize(index, Json.Indented));
            }
            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Move(tmp, zipPath);
            return index.Media.Count;
        }

        public static PackageImportResult Import(MediaLibrary library, string zipPath, long maxBytes)
        {
            var result = new PackageImportResult();
            ZipArchive zip;
            try
            {
                zip = ZipFile.OpenRead(zipPath);
            }
            catch (InvalidDataException)
            {
                result.InvalidPackage = true;
                return result;
            }

            using (zip)
            {
                var indexEntry = zip.GetEntry(IndexName);
                if (indexEntry == null || indexEntry.Length > 50L * 1024 * 1024)
                {
                    result.InvalidPackage = true;
                    return result;
                }

                MediaIndex? index;
                try
                {
                    using var sr = new StreamReader(indexEntry.Open(), Encoding.UTF8);
                    index = JsonSerializer.Deserialize<MediaIndex>(sr.ReadToEnd(), Json.Options);
                }
                catch (JsonException)
                {
                    index = null;
                }
                if (index?.Media == null)
                {
                    result.InvalidPackage = true;
                    return result;
                }

                var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var m in index.Media)
                {
                    if (!m.IsValid())
                    {
                        result.Skipped++;
                        continue;
                    }
                    var entry = zip.GetEntry("media/" + m.FileName);
                    if (entry == null || entry.Length > maxBytes || entry.Length == 0)
                    {
                        result.Skipped++;
                        continue;
                    }

                    var item = m.ToItem();
                    MediaImportResult res;
                    using (var es = entry.Open())
                        res = library.ImportStream(es, item.OriginalName, item.Ext, item.Kind, maxBytes, expectedSha: item.Sha256);

                    if (res.Item == null)
                    {
                        result.Skipped++;
                        continue;
                    }
                    if (res.Status == MediaImportStatus.Imported)
                    {
                        result.Imported++;
                        if (m.DurationMs.HasValue) library.Store.UpdateMediaInfo(res.Item.Id, m.DurationMs, null, null);
                    }
                    else
                    {
                        result.Duplicates++;
                    }
                    available.Add(res.Item.Sha256);
                }

                var linkIndex = new MediaIndex { Media = index.Media.Where(m => available.Contains(m.Sha256)).ToList(), Links = index.Links ?? new List<MediaIndexLink>() };
                result.Links = library.ApplyIndex(linkIndex, _ => true);
                library.OnChanged();
            }
            return result;
        }
    }
}
