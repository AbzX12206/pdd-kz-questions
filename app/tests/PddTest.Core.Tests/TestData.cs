using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PddTest.Core.Media;
using PddTest.Core.Questions;

namespace PddTest.Core.Tests
{
    internal static class TestData
    {
        private static readonly Lazy<string> RepoRootLazy = new Lazy<string>(() =>
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "data", "questions.json")))
                dir = dir.Parent;
            return dir?.FullName ?? throw new InvalidOperationException("data/questions.json not found above the test folder");
        });

        private static readonly Lazy<QuestionLoadResult> RealLazy = new Lazy<QuestionLoadResult>(() =>
            QuestionLoader.LoadFile(Path.Combine(RepoRootLazy.Value, "data", "questions.json")));

        public static string RepoRoot => RepoRootLazy.Value;
        public static string QuestionsPath => Path.Combine(RepoRoot, "data", "questions.json");
        public static string ConfigPath => Path.Combine(RepoRoot, "data", "config.json");
        public static QuestionLoadResult Real => RealLazy.Value;
        public static QuestionBank RealBank => Real.Bank;

        public static Question Q(string id, string topic = "t1", int options = 4, int correct = 0, bool needsImage = false,
            string status = "ok", string[]? signs = null, int difficulty = 1, string[]? texts = null)
            => new Question(id, topic, "norm", "Сұрақ " + id + "?",
                texts ?? Enumerable.Range(0, options).Select(i => "Нұсқа " + i).ToArray(), correct,
                "Түсініктеме", "п. 1", difficulty, signs ?? Array.Empty<string>(), needsImage, new[] { "all" }, status, false, "2026-11-03");

        public static QuestionBank Bank(params Question[] qs) => new QuestionBank(qs, "2026-11-03", "1");

        public static string TempDir()
        {
            var d = Path.Combine(Path.GetTempPath(), "pddtest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        // Minimal valid file headers.
        public static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 1, 2, 3 };
        public static readonly byte[] Jpg = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0, 1, 9, 9 };
        public static readonly byte[] Mp4 = { 0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x70, 0x34, 0x32, 0, 0, 0, 0, 7, 7, 7 };

        public static string WriteFile(string dir, string name, byte[] header, int extra = 0, byte fill = 1)
        {
            var path = Path.Combine(dir, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var bytes = header.Concat(Enumerable.Repeat(fill, extra)).ToArray();
            File.WriteAllBytes(path, bytes);
            return path;
        }
    }

    /// <summary>Image processor stand-in: "decodes" any file that is not named *.bad.*</summary>
    internal sealed class FakeImages : IImageProcessor
    {
        public bool CanDecodeWebp { get; set; } = true;
        public int Calls { get; private set; }
        public List<string> Undecodable { get; } = new List<string>();

        public (int width, int height)? CreateThumbnail(string imagePath, string thumbPath, int maxWidth)
        {
            Calls++;
            if (Undecodable.Any(u => imagePath.EndsWith(u, StringComparison.OrdinalIgnoreCase))) return null;
            File.WriteAllBytes(thumbPath, new byte[] { 1 });
            return (800, 600);
        }
    }
}
