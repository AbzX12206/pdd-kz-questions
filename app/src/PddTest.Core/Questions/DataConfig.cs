using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PddTest.Core.Reports;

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

        public DataConfig(IReadOnlyDictionary<string, double> topicWeights, IReadOnlyList<string> pinnedMarkers, string pddEdition,
            IssueReportSettings? issueReport = null)
        {
            TopicWeights = topicWeights;
            PinnedMarkers = pinnedMarkers;
            PddEdition = pddEdition;
            IssueReport = issueReport ?? IssueReportSettings.Default;
        }

        /// <summary>Where «Қате туралы хабарлау» sends the user ("issue_report" in config.json).</summary>
        public IssueReportSettings IssueReport { get; }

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
            var report = IssueReportSettings.Default;
            if (root.TryGetProperty("issue_report", out var ir) && ir.ValueKind == JsonValueKind.Object)
            {
                string S(string k, string d) => ir.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? d : d;
                int max = ir.TryGetProperty("max_url_length", out var m) && m.ValueKind == JsonValueKind.Number && m.TryGetInt32(out var mi) ? mi : report.MaxUrlLength;
                report = new IssueReportSettings(S("repo_url", report.RepoUrl), S("template", report.Template), S("labels", report.Labels), max);
            }
            return new DataConfig(weights, all, edition, report);
        }
    }
}
