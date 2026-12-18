using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PddTest.Core.Common;

namespace PddTest.Core.Questions
{
    /// <summary>
    /// Kazakh names of topic keys, from data/topics_kk.json ("topics": { key: name }).
    /// The topic key (slug) is never shown to the user: a topic without a name is shown as
    /// "Тақырып N" (the format string comes from the UI resources) and a warning is logged once.
    /// </summary>
    public sealed class TopicNames
    {
        private readonly Dictionary<string, string> _names;
        private readonly Dictionary<string, string> _short;
        private readonly ILog _log;
        private readonly HashSet<string> _warned = new HashSet<string>(StringComparer.Ordinal);
        private readonly object _gate = new object();

        public TopicNames(IDictionary<string, string> names, ILog? log = null, IDictionary<string, string>? shortNames = null)
        {
            _names = Clean(names);
            _short = Clean(shortNames ?? new Dictionary<string, string>());
            _log = log ?? NullLog.Instance;
        }

        private static Dictionary<string, string> Clean(IDictionary<string, string> d)
            => d.Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                .ToDictionary(kv => kv.Key.Trim(), kv => kv.Value.Trim(), StringComparer.Ordinal);

        /// <summary>Short names for menus, lists and charts ("short" in topics_kk.json).</summary>
        public IReadOnlyDictionary<string, string> ShortNames => _short;

        public static TopicNames Empty { get; } = new TopicNames(new Dictionary<string, string>());

        public IReadOnlyDictionary<string, string> Names => _names;

        public static TopicNames LoadFile(string path, ILog? log = null)
        {
            log ??= NullLog.Instance;
            try
            {
                if (!File.Exists(path))
                {
                    log.Warn("topics_kk.json not found; topic names will be numbered");
                    return new TopicNames(new Dictionary<string, string>(), log);
                }
                using var s = File.OpenRead(path);
                return Load(s, log);
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                log.Error("topics_kk.json is not readable", ex);
                return new TopicNames(new Dictionary<string, string>(), log);
            }
        }

        public static TopicNames Load(Stream stream, ILog? log = null)
        {
            using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            var root = doc.RootElement;
            // Either { "topics": { key: name } } or a flat { key: name } object.
            var map = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("topics", out var t) && t.ValueKind == JsonValueKind.Object ? t : root;
            if (map.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in map.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String) names[p.Name] = p.Value.GetString() ?? "";
            }
            var shortNames = new Dictionary<string, string>(StringComparer.Ordinal);
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("short", out var sh) && sh.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in sh.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String) shortNames[p.Name] = p.Value.GetString() ?? "";
            }
            return new TopicNames(names, log, shortNames);
        }

        public string? TryGet(string topic) => topic != null && _names.TryGetValue(topic, out var n) ? n : null;

        /// <summary>
        /// Name for display. Without a name: <paramref name="fallbackFormat"/> with the 1-based position
        /// of the topic in the base (e.g. "Тақырып {0}" → "Тақырып 7"), and a warning in the log.
        /// </summary>
        public string Display(string topic, QuestionBank bank, string fallbackFormat)
        {
            var name = TryGet(topic);
            if (name != null) return name;

            int number = 0;
            for (int i = 0; i < bank.Topics.Count; i++)
                if (bank.Topics[i] == topic) number = i + 1;
            lock (_gate)
            {
                if (_warned.Add(topic ?? ""))
                    _log.Warn("No Kazakh name for topic key '" + topic + "' (shown as number " + number + ")");
            }
            return string.Format(CultureInfo.InvariantCulture, fallbackFormat, number == 0 ? "?" : number.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Short name for menus, lists and charts; the full name when there is no short one.</summary>
        public string DisplayShort(string topic, QuestionBank bank, string fallbackFormat)
            => topic != null && _short.TryGetValue(topic, out var s) ? s : Display(topic!, bank, fallbackFormat);

        /// <summary>Topics of the base that have no name.</summary>
        public IReadOnlyList<string> Missing(QuestionBank bank) => bank.Topics.Where(t => TryGet(t) == null).ToList();
    }
}
