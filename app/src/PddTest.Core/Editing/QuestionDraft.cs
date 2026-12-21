using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PddTest.Core.Questions;

namespace PddTest.Core.Editing
{
    /// <summary>
    /// Editable copy of a question, in the questions.json schema. The source base is never changed: drafts are
    /// stored separately (progress.db and user_questions.json) and merged over it (see <see cref="QuestionMerger"/>).
    /// </summary>
    public sealed class QuestionDraft
    {
        public string Id { get; set; } = "";
        public string Topic { get; set; } = "";
        public string QType { get; set; } = "norm";
        public string Text { get; set; } = "";
        public List<string> Options { get; set; } = new List<string>();

        /// <summary>Index of the correct option in <see cref="Options"/>; -1 = not chosen yet.</summary>
        public int Correct { get; set; } = -1;

        public string Explanation { get; set; } = "";
        public string RuleRef { get; set; } = "";
        public int Difficulty { get; set; } = 2;
        public List<string> SignCodes { get; set; } = new List<string>();
        public bool NeedsImage { get; set; }
        public List<string> AppliesTo { get; set; } = new List<string> { "all" };
        public string Status { get; set; } = "ok";
        public bool NativeReviewed { get; set; }
        public string PddEdition { get; set; } = "";

        /// <summary>"source_doc" (first aid questions); kept as it is, not edited in the form.</summary>
        public string SourceDoc { get; set; } = "";

        /// <summary>"figures": numbered pictures of the question (see <see cref="QuestionFigure"/>).</summary>
        public List<QuestionFigure> Figures { get; set; } = new List<QuestionFigure>();

        /// <summary>"shuffle_options": false keeps the options in data order («1-сурет», «2-сурет», «екеуінде де»).</summary>
        public bool ShuffleOptions { get; set; } = true;

        public static QuestionDraft From(Question q) => new QuestionDraft
        {
            Id = q.Id,
            Topic = q.Topic,
            QType = q.QType,
            Text = q.Text,
            Options = q.Options.ToList(),
            Correct = q.Correct,
            Explanation = q.Explanation,
            RuleRef = q.RuleRef,
            Difficulty = q.Difficulty,
            SignCodes = q.SignCodes.ToList(),
            NeedsImage = q.NeedsImage,
            AppliesTo = q.AppliesTo.ToList(),
            Status = q.Status,
            NativeReviewed = q.NativeReviewed,
            PddEdition = q.PddEdition,
            SourceDoc = q.SourceDoc,
            Figures = q.Figures.ToList(),
            ShuffleOptions = q.ShuffleOptions,
        };

        public QuestionDraft Clone()
        {
            var c = (QuestionDraft)MemberwiseClone();
            c.Options = Options.ToList();
            c.SignCodes = SignCodes.ToList();
            c.AppliesTo = AppliesTo.ToList();
            c.Figures = Figures.ToList();
            return c;
        }

        /// <summary>Question for the quiz. Only valid drafts (no validation errors) are turned into questions.</summary>
        public Question ToQuestion() => new Question(
            Id, Topic.Trim(), QType, Text.Trim(), Options.Select(o => o.Trim()).ToList(), Correct, Explanation.Trim(), RuleRef.Trim(),
            Math.Max(1, Math.Min(3, Difficulty)), SignCodes.Select(s => s.Trim()).Where(s => s.Length > 0).ToList(), NeedsImage,
            AppliesTo.Count == 0 ? new[] { "all" } : (IReadOnlyList<string>)AppliesTo.ToList(), Status, NativeReviewed, PddEdition, SourceDoc.Trim(),
            Figures.ToList(), ShuffleOptions);

        /// <summary>
        /// Fingerprint of the content a user can edit. A base question whose fingerprint differs from the one stored
        /// with an edit was changed by a base update (conflict).
        /// </summary>
        public string Fingerprint()
        {
            var sb = new StringBuilder();
            void Add(string s) => sb.Append(s.Trim()).Append('\u001f');
            Add(Topic); Add(Text);
            foreach (var o in Options) Add(o);
            sb.Append('\u001e');
            Add(Correct.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Add(Explanation); Add(RuleRef);
            Add(Difficulty.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var s in SignCodes) Add(s);
            sb.Append('\u001e');
            Add(NeedsImage ? "1" : "0");
            // Added in 0.5.0-pre3; left out when default, so fingerprints stored by earlier versions still match.
            if (Figures.Count > 0 || !ShuffleOptions)
            {
                sb.Append('\u001e');
                foreach (var f in Figures) Add(f.ToString());
                Add(ShuffleOptions ? "shuffle" : "fixed");
            }
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
            return string.Concat(hash.Take(12).Select(b => b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)));
        }

        /// <summary>Same editable content (ignores status, review flag and edition).</summary>
        public bool SameContent(QuestionDraft other) => Fingerprint() == other.Fingerprint();

        // ---------- JSON in the questions.json schema ----------

        public static readonly JsonWriterOptions WriterOptions = new JsonWriterOptions
        {
            Indented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // Kazakh text stays readable in the file
        };

        /// <summary>Writes one question object with every field validate.py requires.</summary>
        public void WriteJson(Utf8JsonWriter w, string origin)
        {
            w.WriteStartObject();
            w.WriteString("id", Id);
            w.WriteString("topic", Topic.Trim());
            w.WriteString("qtype", string.IsNullOrEmpty(QType) ? "norm" : QType);
            w.WriteString("question", Text.Trim());
            w.WriteStartArray("options");
            foreach (var o in Options) w.WriteStringValue(o.Trim());
            w.WriteEndArray();
            w.WriteNumber("correct", Correct);
            w.WriteString("explanation", Explanation.Trim());
            w.WriteString("rule_ref", RuleRef.Trim());
            if (SourceDoc.Trim().Length > 0) w.WriteString("source_doc", SourceDoc.Trim());
            w.WriteNumber("difficulty", Math.Max(1, Math.Min(3, Difficulty)));
            w.WriteStartArray("sign_codes");
            foreach (var s in SignCodes.Select(x => x.Trim()).Where(x => x.Length > 0)) w.WriteStringValue(s);
            w.WriteEndArray();
            w.WriteBoolean("needs_image", NeedsImage);
            if (Figures.Count > 0)
            {
                w.WriteStartArray("figures");
                foreach (var f in Figures)
                {
                    w.WriteStartObject();
                    w.WriteString("label", f.Label);
                    w.WriteString("kind", f.Kind);
                    w.WriteString("ref", f.Ref.Trim());
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (!ShuffleOptions) w.WriteBoolean("shuffle_options", false);
            w.WriteStartArray("applies_to");
            foreach (var a in AppliesTo.Count == 0 ? new List<string> { "all" } : AppliesTo) w.WriteStringValue(a);
            w.WriteEndArray();
            w.WriteString("lang", "kk");
            w.WriteString("origin", origin);
            w.WriteString("pdd_edition", PddEdition);
            w.WriteString("status", string.IsNullOrEmpty(Status) ? "ok" : Status);
            w.WriteBoolean("native_reviewed", NativeReviewed);
            w.WriteEndObject();
        }

        public string ToJson(string origin)
        {
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, WriterOptions)) WriteJson(w, origin);
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        /// <summary>Reads a draft written by <see cref="ToJson"/> (or one question object of questions.json).</summary>
        public static QuestionDraft? FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                using var doc = JsonDocument.Parse(json);
                return FromElement(doc.RootElement);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>Lenient reader: unlike <see cref="QuestionLoader"/> it also reads incomplete drafts.</summary>
        public static QuestionDraft? FromElement(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.Object) return null;
            string S(string n) => e.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";
            int I(string n, int d) => e.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v) ? v : d;
            bool B(string n) => e.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.True;
            List<string> L(string n)
            {
                var list = new List<string>();
                if (e.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.Array)
                    foreach (var x in p.EnumerateArray())
                        if (x.ValueKind == JsonValueKind.String) list.Add(x.GetString() ?? "");
                return list;
            }
            var figures = new List<QuestionFigure>();
            if (e.TryGetProperty("figures", out var fp) && fp.ValueKind == JsonValueKind.Array)
                foreach (var x in fp.EnumerateArray())
                {
                    if (x.ValueKind != JsonValueKind.Object) continue;
                    string F(string n) => x.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.String ? (p.GetString() ?? "").Trim() : "";
                    figures.Add(new QuestionFigure(F("label"), F("kind"), F("ref")));
                }
            return new QuestionDraft
            {
                Id = S("id").Trim(),
                Topic = S("topic"),
                QType = S("qtype"),
                Text = S("question"),
                Options = L("options"),
                Correct = I("correct", -1),
                Explanation = S("explanation"),
                RuleRef = S("rule_ref"),
                Difficulty = I("difficulty", 2),
                SignCodes = L("sign_codes"),
                NeedsImage = B("needs_image"),
                AppliesTo = L("applies_to"),
                Status = S("status").Length == 0 ? "ok" : S("status"),
                NativeReviewed = B("native_reviewed"),
                PddEdition = S("pdd_edition"),
                SourceDoc = S("source_doc"),
                Figures = figures,
                ShuffleOptions = !(e.TryGetProperty("shuffle_options", out var sp) && sp.ValueKind == JsonValueKind.False),
            };
        }
    }
}
