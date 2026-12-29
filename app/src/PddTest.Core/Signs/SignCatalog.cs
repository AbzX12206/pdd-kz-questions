using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using PddTest.Core.Common;
using PddTest.Core.Questions;

namespace PddTest.Core.Signs
{
    public enum SignKind
    {
        Sign,
        Marking,
    }

    /// <summary>One road sign (Appendix 1) or road marking (Appendix 2) from data/signs.json.</summary>
    public sealed class SignRecord
    {
        public string Code { get; set; } = "";
        public SignKind Kind { get; set; }
        public string GroupKey { get; set; } = "";
        public string GroupName { get; set; } = "";
        public string Name { get; set; } = "";

        /// <summary>The Appendix gives no separate name; <see cref="Name"/> is "1.1 таңбасы".</summary>
        public bool NameFromCode { get; set; }

        public string Description { get; set; } = "";
        public string RuleRef { get; set; } = "";

        /// <summary>Path of the drawn picture relative to the data folder (signs/svg/3.24.svg), or null. Fallback only.</summary>
        public string? Svg { get; set; }

        /// <summary>
        /// Picture the app shows, relative to the data folder: the official image (signs/official/3.24.jpg) when there is one,
        /// otherwise the drawn SVG. Null when there is none.
        /// </summary>
        public string? Image { get; set; }

        /// <summary>"svg", "jpeg" or "png".</summary>
        public string? ImageFormat { get; set; }

        public bool IsRaster => ImageFormat == "jpeg" || ImageFormat == "png";

        public string? Source { get; set; }

        /// <summary>The picture was compared with the official image with no differences.</summary>
        public bool Verified { get; set; }

        /// <summary>Other pictures of the same code, each for the questions it lists (data/signs/variants.json): a second official
        /// picture, or a sign drawn for questions whose official picture shows another value (data/signs/drawn, SVG).</summary>
        public IReadOnlyList<SignVariant> Variants { get; set; } = Array.Empty<SignVariant>();

        /// <summary>This record with the picture meant for the question: a copy with the variant's picture, or the record itself.</summary>
        public SignRecord ForPicture(string questionId)
        {
            var v = Variants.FirstOrDefault(x => x.Questions.Contains(questionId));
            if (v == null) return this;
            var copy = (SignRecord)MemberwiseClone();
            copy.Image = v.Image;
            copy.ImageFormat = v.ImageFormat;
            return copy;
        }

        /// <summary>"sign:3.24" or "marking:1.1": unique across both appendices.</summary>
        public string Key => KeyOf(Kind, Code);

        public bool HasPicture => !string.IsNullOrEmpty(Image);

        /// <summary>Can be used in "Белгіні тап" and shown with questions.</summary>
        public bool IsUsable => HasPicture && Verified;

        public static string KeyOf(SignKind kind, string code) => (kind == SignKind.Sign ? "sign:" : "marking:") + code;

        public override string ToString() => Key;
    }

    /// <summary>A second official picture of a code, or one drawn for the listed questions, shown instead of the main one with them only.</summary>
    public sealed class SignVariant
    {
        public string Id { get; set; } = "";
        public string Image { get; set; } = "";
        public string? ImageFormat { get; set; }
        public IReadOnlyList<string> Questions { get; set; } = Array.Empty<string>();
    }

    /// <summary>All signs and markings, with lookups by code and by question.</summary>
    public sealed class SignCatalog
    {
        private readonly Dictionary<string, SignRecord> _byKey;
        private readonly Dictionary<string, List<SignRecord>> _byCode;

        public static readonly SignCatalog Empty = new SignCatalog(Array.Empty<SignRecord>());

        public SignCatalog(IEnumerable<SignRecord> records)
        {
            All = records.ToList();
            _byKey = new Dictionary<string, SignRecord>(StringComparer.Ordinal);
            _byCode = new Dictionary<string, List<SignRecord>>(StringComparer.Ordinal);
            foreach (var r in All)
            {
                _byKey[r.Key] = r;
                if (!_byCode.TryGetValue(r.Code, out var l)) _byCode[r.Code] = l = new List<SignRecord>();
                l.Add(r);
            }
        }

        public IReadOnlyList<SignRecord> All { get; }

        public IEnumerable<SignRecord> Usable => All.Where(r => r.IsUsable);

        public SignRecord? Find(string key) => _byKey.TryGetValue(key, out var r) ? r : null;

        public SignRecord? Find(SignKind kind, string code) => Find(SignRecord.KeyOf(kind, code));

        /// <summary>Groups in file order: (key, Kazakh name).</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Groups
            => All.GroupBy(r => r.GroupKey).Select(g => new KeyValuePair<string, string>(g.Key, g.First().GroupName)).ToList();

        /// <summary>
        /// The record a question means by a code. A code such as 1.13 is both a sign and a marking:
        /// the question's rule_ref decides ("1-қосымша, X" sign, "2-қосымша, X" marking), then the topic
        /// "razmetka"; otherwise it is a sign. Same rule as scripts/signs_common.py.
        /// </summary>
        public SignRecord? Resolve(Question q, string code)
        {
            if (!_byCode.TryGetValue(code, out var list) || list.Count == 0) return null;
            if (list.Count == 1) return list[0];
            var rr = q.RuleRef ?? "";
            string tail = "(?![\\d.]*\\d)";
            bool m1 = Regex.IsMatch(rr, "1-қосымша,\\s*" + Regex.Escape(code) + tail);
            bool m2 = Regex.IsMatch(rr, "2-қосымша,\\s*" + Regex.Escape(code) + tail);
            SignKind kind = m2 && !m1 ? SignKind.Marking
                : m1 && !m2 ? SignKind.Sign
                : q.Topic == "razmetka" ? SignKind.Marking : SignKind.Sign;
            return list.FirstOrDefault(r => r.Kind == kind) ?? list[0];
        }

        /// <summary>Records of a question's sign_codes, in order, without repeats.</summary>
        public IReadOnlyList<SignRecord> ForQuestion(Question q)
        {
            var list = new List<SignRecord>();
            foreach (var c in q.SignCodes ?? Array.Empty<string>())
            {
                var r = Resolve(q, c);
                if (r != null && !list.Contains(r)) list.Add(r);
            }
            return list;
        }

        /// <summary>Pictures shown with a question: verified only; a question may have its own variant of a sign's picture.</summary>
        public IReadOnlyList<SignRecord> PicturesForQuestion(Question q)
            => ForQuestion(q).Where(r => r.IsUsable).Select(r => r.ForPicture(q.Id)).ToList();

        /// <summary>
        /// Sign pictures to show next to a question. Media the user attached has priority: then none are shown.
        /// </summary>
        public IReadOnlyList<SignRecord> PicturesToShow(Question q, bool hasUserMedia)
            => hasUserMedia ? (IReadOnlyList<SignRecord>)Array.Empty<SignRecord>() : PicturesForQuestion(q);

        /// <summary>"Суреті жоқ сұрақтар": needs_image, no media of the user's own and no verified sign picture.</summary>
        public bool IsWithoutImage(Question q, bool hasUserMedia) => q.NeedsImage && !hasUserMedia && PicturesForQuestion(q).Count == 0;

        /// <summary>Questions whose sign_codes point to a record.</summary>
        public IReadOnlyList<Question> QuestionsFor(SignRecord r, IEnumerable<Question> questions)
            => questions.Where(q => (q.SignCodes?.Contains(r.Code) ?? false) && Resolve(q, r.Code) == r).ToList();

        public static SignCatalog LoadFile(string path, ILog? log = null)
        {
            try
            {
                if (!File.Exists(path))
                {
                    log?.Warn("signs.json not found: " + path);
                    return Empty;
                }
                return Parse(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                log?.Error("signs.json could not be read", ex);
                return Empty;
            }
        }

        /// <summary>Reads both the old schema (code, kind, group, name_kk, description_kk, rule_ref) and the new one.</summary>
        public static SignCatalog Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var arr = root.ValueKind == JsonValueKind.Array ? root : root.GetProperty("signs");
            var list = new List<SignRecord>();
            foreach (var e in arr.EnumerateArray())
            {
                string code = Str(e, "code") ?? "";
                if (code.Length == 0) continue;
                var kind = Str(e, "kind") == "marking" ? SignKind.Marking : SignKind.Sign;
                string group = Str(e, "group_name_kk") ?? Str(e, "group") ?? "";
                string name = Str(e, "name_kk") ?? "";
                bool fromCode = Bool(e, "name_from_code");
                if (name.Length == 0)
                {
                    name = code + " таңбасы";
                    fromCode = true;
                }
                string? svg = Str(e, "svg");
                if (string.IsNullOrEmpty(svg)) svg = null;
                // Schema 2 without "image": the drawn SVG is the picture.
                string? image = Str(e, "image");
                if (string.IsNullOrEmpty(image)) image = svg;
                string? format = Str(e, "image_format") ?? (image == null ? null : FormatOf(image));
                list.Add(new SignRecord
                {
                    Code = code,
                    Kind = kind,
                    GroupKey = Str(e, "group_key") ?? DefaultGroupKey(kind, group),
                    GroupName = group,
                    Name = name,
                    NameFromCode = fromCode,
                    Description = Str(e, "description_kk") ?? "",
                    RuleRef = Str(e, "related_rule_ref") ?? Str(e, "rule_ref") ?? "",
                    Svg = svg,
                    Image = image,
                    ImageFormat = format,
                    Source = Str(e, "source"),
                    Verified = Bool(e, "verified") && image != null,
                    Variants = VariantsOf(e),
                });
            }
            return new SignCatalog(list);
        }

        private static IReadOnlyList<SignVariant> VariantsOf(JsonElement e)
        {
            var list = new List<SignVariant>();
            if (!e.TryGetProperty("variants", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
            foreach (var v in arr.EnumerateArray())
            {
                string? image = Str(v, "image");
                if (string.IsNullOrEmpty(image) || !v.TryGetProperty("questions", out var qs) || qs.ValueKind != JsonValueKind.Array) continue;
                list.Add(new SignVariant
                {
                    Id = Str(v, "id") ?? "",
                    Image = image!,
                    ImageFormat = Str(v, "image_format") ?? FormatOf(image!),
                    Questions = qs.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList(),
                });
            }
            return list;
        }

        private static string? FormatOf(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            return ext switch { ".svg" => "svg", ".jpg" => "jpeg", ".jpeg" => "jpeg", ".png" => "png", _ => null };
        }

        private static string DefaultGroupKey(SignKind kind, string group)
        {
            var m = Regex.Match(group, "^\\s*(\\d+)");
            return (kind == SignKind.Sign ? "sign-" : "marking-") + (m.Success ? m.Groups[1].Value : "?");
        }

        private static string? Str(JsonElement e, string name)
            => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static bool Bool(JsonElement e, string name)
            => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    }
}
