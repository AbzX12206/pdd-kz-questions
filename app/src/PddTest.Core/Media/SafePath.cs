using System;
using System.IO;
using System.Linq;

namespace PddTest.Core.Media
{
    /// <summary>Path checks that keep every media file inside the media folder.</summary>
    public static class SafePath
    {
        /// <summary>
        /// Combines root and a relative name and makes sure the result stays inside root
        /// (no "..", no absolute paths, no drive letters). Throws <see cref="UnauthorizedAccessException"/> otherwise.
        /// </summary>
        public static string Combine(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative)) throw new UnauthorizedAccessException("Empty path");
            var rel = relative.Replace('\\', '/');
            if (rel.StartsWith("/", StringComparison.Ordinal) || rel.Contains(':') || rel.Split('/').Any(p => p == ".." || p == "."))
                throw new UnauthorizedAccessException("Path escapes the media folder");
            if (rel.IndexOfAny(Path.GetInvalidPathChars()) >= 0) throw new UnauthorizedAccessException("Invalid characters");

            var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(Path.Combine(fullRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("Path escapes the media folder");
            return full;
        }

        /// <summary>True for a stored media file name: 64 hex chars plus an allowed extension.</summary>
        public static bool IsStoredName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var ext = Path.GetExtension(name).ToLowerInvariant();
            var stem = Path.GetFileNameWithoutExtension(name);
            return stem.Length == 64 && stem.All(Uri.IsHexDigit)
                && (MediaFormats.ImageExtensions.Contains(ext) || MediaFormats.VideoExtensions.Contains(ext));
        }

        /// <summary>File name only, for display; strips any folder part.</summary>
        public static string DisplayName(string originalPath)
        {
            var n = (originalPath ?? "").Replace('\\', '/');
            int i = n.LastIndexOf('/');
            n = i >= 0 ? n.Substring(i + 1) : n;
            return n.Length > 120 ? n.Substring(0, 120) : n;
        }
    }
}
