using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PddTest.Core.Questions
{
    /// <summary>
    /// The parts of data/config.json the app uses: topic weights for exams and the markers of
    /// "all of the above" style options. Missing file or fields fall back to built-in defaults.
    /// </summary>
    public sealed class DataConfig
    {
        /// <summary>Built-in markers used when config.json has none. Matched against the start of an option.</summary>
        public static readonly IReadOnlyList<string> DefaultPinnedMarkers = new[]
        {
            "барлығы дұрыс",
            "барлық жауап дұрыс",
            "жоғарыда аталғандардың барлығ",
            "жоғарыдағылардың бәрі",
            "жоғарыдағылардың барлығы",
            "ешқайсысы дұрыс емес",
            "дұрыс жауап жоқ",
        };

        public DataConfig(IReadOnlyDictionary<string, double> topicWeights, IReadOnlyList<string> pinnedMarkers, string pddEdition)
        {
            TopicWeights = topicWeights;
            PinnedMarkers = pinnedMarkers;
            PddEdition = pddEdition;
        }

        public static DataConfig Default { get; } = new DataConfig(new Dictionary<string, double>(), DefaultPinnedMarkers, "");

        /// <summary>Topic slug → relative weight (the "topics" quotas in config.json). Empty means "by topic size".</summary>
        public IReadOnlyDictionary<string, double> TopicWeights { get; }

        public IReadOnlyList<string> PinnedMarkers { get; }
        public string PddEdition { get; }

        public static DataConfig LoadFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return Default;
                using var s = File.OpenRead(path);
                return Load(s);
            }
            catch (Exception)
            {
                return Default;
            }
        }

        public static DataConfig Load(Stream stream)
        {
            using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Default;

            var weights = new Dictionary<string, double>(StringComparer.Ordinal);
            if (root.TryGetProperty("topics", out var topics) && topics.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in topics.EnumerateObject())
                {
                    if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetDouble(out var w) && w > 0)
                        weights[p.Name] = w;
                }
            }

            var markers = new List<string>();
            foreach (var key in new[] { "all_correct_markers", "none_correct_markers", "pinned_last_markers" })
            {
                if (root.TryGetProperty(key, out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var m in arr.EnumerateArray())
                        if (m.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(m.GetString()))
                            markers.Add(m.GetString()!);
                }
            }

            // Config markers extend the built-in list; the built-in list covers wordings the config may miss.
            var all = markers.Concat(DefaultPinnedMarkers)
                .Select(Options.OptionShuffler.Normalize)
                .Where(m => m.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var edition = root.TryGetProperty("pdd_edition", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : "";
            return new DataConfig(weights, all, edition);
        }
    }
}
