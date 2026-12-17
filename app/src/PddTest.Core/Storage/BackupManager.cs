using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PddTest.Core.Storage
{
    /// <summary>Keeps the last N copies of progress.db in the backups folder.</summary>
    public static class BackupManager
    {
        public const int Keep = 5;
        private const string Prefix = "progress-";

        /// <summary>Backups, newest first.</summary>
        public static IReadOnlyList<string> List(string dir)
        {
            if (!Directory.Exists(dir)) return Array.Empty<string>();
            return Directory.GetFiles(dir, Prefix + "*.db")
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
                .ToList();
        }

        public static string Create(ProgressStore store, string dir, DateTime now, int keep = Keep)
        {
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, Prefix + now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".db");
            var tmp = file + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);
            store.BackupTo(tmp);
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            Prune(dir, keep);
            return file;
        }

        /// <summary>One backup per day is enough for automatic backups on startup.</summary>
        public static bool HasBackupFor(string dir, DateTime day)
        {
            var tag = Prefix + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            return List(dir).Any(f => Path.GetFileName(f).StartsWith(tag, StringComparison.Ordinal));
        }

        public static void Prune(string dir, int keep = Keep)
        {
            foreach (var old in List(dir).Skip(keep))
            {
                try { File.Delete(old); }
                catch (IOException) { /* in use; next time */ }
            }
        }
    }
}
