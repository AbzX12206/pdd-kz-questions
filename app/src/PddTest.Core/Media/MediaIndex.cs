using System;
using System.Collections.Generic;
using System.Linq;
using PddTest.Core.Storage;

namespace PddTest.Core.Media
{
    /// <summary>media_index.json: the list of media files and their links to questions (also inside a media package).</summary>
    public sealed class MediaIndex
    {
        public int Version { get; set; } = 1;
        public List<MediaIndexItem> Media { get; set; } = new List<MediaIndexItem>();
        public List<MediaIndexLink> Links { get; set; } = new List<MediaIndexLink>();
    }

    public sealed class MediaIndexItem
    {
        public string Sha256 { get; set; } = "";
        public string Kind { get; set; } = "image";
        public string Ext { get; set; } = "";
        public string OriginalName { get; set; } = "";
        public long Size { get; set; }
        public long? DurationMs { get; set; }
        public int? Width { get; set; }
        public int? Height { get; set; }

        public string FileName => Sha256 + Ext;

        public bool IsValid()
            => SafePath.IsStoredName(FileName) && (Kind == "image" || Kind == "video") && MediaFormats.KindOf(Ext) != null;

        public MediaItem ToItem() => new MediaItem
        {
            Sha256 = Sha256.ToLowerInvariant(),
            Kind = Kind == "video" ? MediaKind.Video : MediaKind.Image,
            Ext = Ext.ToLowerInvariant(),
            OriginalName = SafePath.DisplayName(OriginalName),
            Size = Size,
            DurationMs = DurationMs,
            Width = Width,
            Height = Height,
            AddedAtUtc = DateTime.UtcNow,
        };
    }

    public sealed class MediaIndexLink
    {
        public string? QuestionId { get; set; }
        public string? Sha256 { get; set; }
        public int Position { get; set; }
        public string? Caption { get; set; }
    }
}
