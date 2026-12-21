using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PddTest.Core.Common;

namespace PddTest.Core.Scenes
{
    /// <summary>One drawn road situation (data/scenes/index.json, written by scripts/scenes/build_scenes.py).</summary>
    public sealed class SceneEntry
    {
        public SceneEntry(string questionId, string svg, bool verified)
        {
            QuestionId = questionId;
            Svg = svg;
            Verified = verified;
        }

        public string QuestionId { get; }

        /// <summary>Path relative to the data folder, always scenes/svg/&lt;id&gt;.svg.</summary>
        public string Svg { get; }

        /// <summary>Passed the independent check; only these are shown.</summary>
        public bool Verified { get; }
    }

    /// <summary>
    /// Scenes of road situations for questions. Only verified scenes count: a scene that was not checked
    /// against its question is never shown and does not make a question "with a picture".
    /// </summary>
    public sealed class SceneCatalog
    {
        public static readonly SceneCatalog Empty = new SceneCatalog(Array.Empty<SceneEntry>());

        private readonly Dictionary<string, SceneEntry> _verified;

        public SceneCatalog(IEnumerable<SceneEntry> entries)
        {
            All = entries.ToList();
            _verified = new Dictionary<string, SceneEntry>(StringComparer.Ordinal);
            foreach (var e in All)
                if (e.Verified) _verified[e.QuestionId] = e;
        }

        public IReadOnlyList<SceneEntry> All { get; }

        public IReadOnlyCollection<string> VerifiedQuestionIds => _verified.Keys;

        /// <summary>The verified scene of a question, or null.</summary>
        public SceneEntry? For(string questionId) => _verified.TryGetValue(questionId, out var e) ? e : null;

        public bool HasScene(string questionId) => _verified.ContainsKey(questionId);

        public static SceneCatalog Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var list = new List<SceneEntry>();
            if (!doc.RootElement.TryGetProperty("scenes", out var arr) || arr.ValueKind != JsonValueKind.Array) return Empty;
            foreach (var e in arr.EnumerateArray())
            {
                string id = e.TryGetProperty("question", out var q) && q.ValueKind == JsonValueKind.String ? q.GetString()! : "";
                string svg = e.TryGetProperty("svg", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString()! : "";
                bool verified = e.TryGetProperty("verified", out var v) && v.ValueKind == JsonValueKind.True;
                // The picture must be scenes/svg/<the same id>.svg: no other folder, no "..".
                if (id.Length == 0 || svg != "scenes/svg/" + id + ".svg" || id.IndexOfAny(new[] { '/', '\\', '.' }) >= 0) continue;
                list.Add(new SceneEntry(id, svg, verified));
            }
            return new SceneCatalog(list);
        }

        public static SceneCatalog LoadFile(string path, ILog? log = null)
        {
            try
            {
                if (!File.Exists(path))
                {
                    log?.Warn("scenes/index.json not found: " + path);
                    return Empty;
                }
                return Parse(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                log?.Error("scenes/index.json could not be read", ex);
                return Empty;
            }
        }
    }
}
