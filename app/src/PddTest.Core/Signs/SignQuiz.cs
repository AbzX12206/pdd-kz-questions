using System;
using System.Collections.Generic;
using System.Linq;

namespace PddTest.Core.Signs
{
    public enum SignTaskType
    {
        /// <summary>The picture is shown; choose the name.</summary>
        PictureToName,

        /// <summary>The name is shown; choose the picture.</summary>
        NameToPicture,
    }

    public sealed class SignTask
    {
        public SignTask(SignTaskType type, SignRecord answer, IReadOnlyList<SignRecord> options)
        {
            Type = type;
            Answer = answer;
            Options = options;
        }

        public SignTaskType Type { get; }
        public SignRecord Answer { get; }

        /// <summary>3 to 6 options; exactly one is <see cref="Answer"/>, the others are from the same group.</summary>
        public IReadOnlyList<SignRecord> Options { get; }

        public int CorrectIndex => Options.ToList().IndexOf(Answer);
    }

    /// <summary>Builds "Белгіні тап" tasks from verified signs only.</summary>
    public static class SignQuizBuilder
    {
        public const int MinOptions = 3;
        public const int MaxOptions = 6;

        /// <summary>
        /// Wrong options for a record: other verified records of the same group whose name differs from the answer's
        /// and from each other (several signs share a name, e.g. 1.4.1–1.4.6, and could not be told apart by name).
        /// </summary>
        public static IReadOnlyList<SignRecord> Distractors(SignCatalog catalog, SignRecord answer)
        {
            var names = new HashSet<string>(StringComparer.Ordinal) { Norm(answer.Name) };
            var list = new List<SignRecord>();
            foreach (var r in catalog.Usable.Where(r => r.GroupKey == answer.GroupKey && r.Key != answer.Key))
                if (names.Add(Norm(r.Name))) list.Add(r);
            return list;
        }

        /// <summary>Records that can be asked: verified, with at least two wrong options in their group.</summary>
        public static IReadOnlyList<SignRecord> Eligible(SignCatalog catalog)
            => catalog.Usable.Where(r => Distractors(catalog, r).Count >= MinOptions - 1).ToList();

        public static SignTask? Build(SignCatalog catalog, SignRecord answer, SignTaskType type, int optionCount, Random rng)
        {
            if (!answer.IsUsable) return null;
            optionCount = Math.Max(MinOptions, Math.Min(MaxOptions, optionCount));
            var pool = Distractors(catalog, answer).ToList();
            if (pool.Count < MinOptions - 1) return null;
            var wrong = pool.OrderBy(_ => rng.Next()).Take(optionCount - 1).ToList();
            var options = wrong.Concat(new[] { answer }).OrderBy(_ => rng.Next()).ToList();
            return new SignTask(type, answer, options);
        }

        /// <summary>A session: the given records (or all eligible ones, shuffled), task types alternating at random.</summary>
        public static IReadOnlyList<SignTask> BuildSession(SignCatalog catalog, IEnumerable<SignRecord>? items, int optionCount, Random rng, int? limit = null)
        {
            var source = (items ?? Eligible(catalog).OrderBy(_ => rng.Next())).ToList();
            var tasks = new List<SignTask>();
            foreach (var r in source)
            {
                var type = rng.Next(2) == 0 ? SignTaskType.PictureToName : SignTaskType.NameToPicture;
                var t = Build(catalog, r, type, optionCount, rng);
                if (t != null) tasks.Add(t);
                if (limit.HasValue && tasks.Count >= limit.Value) break;
            }
            return tasks;
        }

        private static string Norm(string s) => s.Trim().ToLowerInvariant();
    }
}
