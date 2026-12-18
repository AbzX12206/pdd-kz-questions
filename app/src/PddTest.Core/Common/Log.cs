using System;
using System.IO;
using System.Linq;
using System.Text;

namespace PddTest.Core.Common
{
    public interface ILog
    {
        void Info(string message);
        void Warn(string message);
        void Error(string message, Exception? ex = null);
    }

    public sealed class NullLog : ILog
    {
        public static NullLog Instance { get; } = new NullLog();
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? ex = null) { }
    }

    /// <summary>
    /// Local file log, one file per day, the last 10 kept. Personal data is kept out: the user profile path
    /// is replaced with a placeholder and messages never contain question answers or file names chosen by the user.
    /// </summary>
    public sealed class FileLog : ILog
    {
        private readonly string _dir;
        private readonly object _gate = new object();
        private static readonly string Profile = SafeProfile();

        public FileLog(string dir)
        {
            _dir = dir;
            try
            {
                Directory.CreateDirectory(dir);
                foreach (var old in new DirectoryInfo(dir).GetFiles("app-*.log").OrderByDescending(f => f.Name).Skip(10))
                    old.Delete();
            }
            catch (Exception)
            {
                // Logging must never break the app.
            }
        }

        public void Info(string message) => Write("INFO", message, null);
        public void Warn(string message) => Write("WARN", message, null);
        public void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

        private void Write(string level, string message, Exception? ex)
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(' ').Append(level).Append(' ').Append(Scrub(message));
                if (ex != null) sb.AppendLine().Append(Scrub(ex.ToString()));
                sb.AppendLine();
                var file = Path.Combine(_dir, "app-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                lock (_gate) File.AppendAllText(file, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception)
            {
                // ignore
            }
        }

        public static string Scrub(string s)
        {
            if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(Profile)) return s;
            return s.Replace(Profile, "%USERPROFILE%");
        }

        private static string SafeProfile()
        {
            try { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
            catch (Exception) { return ""; }
        }
    }
}
