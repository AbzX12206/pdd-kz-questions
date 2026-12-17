using System;
using System.Globalization;
using System.Windows;
using PddTest.Core.Common;

namespace PddTest.App.Services
{
    /// <summary>UI strings live in Resources/Strings.kk.xaml; code reads them through this class only.</summary>
    public static class Loc
    {
        public static ILog Log { get; set; } = NullLog.Instance;

        public static string Get(string key)
        {
            if (Application.Current?.TryFindResource(key) is string s) return s;
            Log.Warn("Missing UI string: " + key);
            return "…";
        }

        public static string Format(string key, params object[] args)
        {
            try { return string.Format(CultureInfo.CurrentCulture, Get(key), args); }
            catch (FormatException) { return Get(key); }
        }

        public static CultureInfo Culture { get; } = CreateCulture();

        private static CultureInfo CreateCulture()
        {
            try { return CultureInfo.GetCultureInfo("kk-KZ"); }
            catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
        }

        /// <summary>"12:05" or "1:02:05".</summary>
        public static string Duration(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return t.TotalHours >= 1
                ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                : string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", t.Minutes, t.Seconds);
        }

        public static string Percent(double p) => Math.Round(p).ToString("0", CultureInfo.InvariantCulture) + "%";

        public static string Date(DateTime local) => local.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

        public static string Size(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " " + Get("S.Unit.GB");
            if (bytes >= 1024L * 1024) return (bytes / 1024.0 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " " + Get("S.Unit.MB");
            return Math.Max(1, bytes / 1024).ToString(CultureInfo.InvariantCulture) + " " + Get("S.Unit.KB");
        }
    }
}
