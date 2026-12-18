using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PddTest.Core.Storage;

namespace PddTest.Core.Media
{
    public static class MediaFormats
    {
        public static readonly IReadOnlyList<string> ImageExtensions = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };
        public static readonly IReadOnlyList<string> VideoExtensions = new[] { ".mp4", ".m4v", ".wmv", ".avi" };

        /// <summary>Formats we recognise but Windows Media Foundation usually cannot play: the user gets a "convert to MP4" hint.</summary>
        public static readonly IReadOnlyList<string> UnsupportedVideoExtensions = new[] { ".webm", ".mkv", ".flv", ".mov", ".3gp", ".ogv", ".mpg", ".mpeg", ".ts" };

        public static MediaKind? KindOf(string path)
        {
            var ext = NormalizeExt(path);
            if (ImageExtensions.Contains(ext)) return MediaKind.Image;
            if (VideoExtensions.Contains(ext)) return MediaKind.Video;
            return null;
        }

        public static bool IsUnsupportedVideo(string path) => UnsupportedVideoExtensions.Contains(NormalizeExt(path));

        public static string NormalizeExt(string path)
        {
            var ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            return ext == ".jpeg" ? ".jpg" : ext;
        }

        /// <summary>Checks magic bytes so a renamed file of another type is rejected.</summary>
        public static bool HeaderMatches(string ext, byte[] head, int count)
        {
            bool StartsWith(params byte[] sig) => count >= sig.Length && sig.Select((b, i) => head[i] == b).All(x => x);
            bool At(int offset, string ascii) => count >= offset + ascii.Length && ascii.Select((c, i) => head[offset + i] == (byte)c).All(x => x);

            switch (ext)
            {
                case ".jpg": return StartsWith(0xFF, 0xD8, 0xFF);
                case ".png": return StartsWith(0x89, 0x50, 0x4E, 0x47);
                case ".bmp": return At(0, "BM");
                case ".gif": return At(0, "GIF8");
                case ".webp": return At(0, "RIFF") && At(8, "WEBP");
                case ".avi": return At(0, "RIFF") && At(8, "AVI ");
                case ".wmv": return StartsWith(0x30, 0x26, 0xB2, 0x75);
                case ".mp4":
                case ".m4v": return At(4, "ftyp") || At(4, "moov") || At(4, "mdat") || At(4, "free") || At(4, "wide");
                default: return false;
            }
        }
    }
}
