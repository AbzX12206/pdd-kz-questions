using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace PddTest.Core.Questions
{
    /// <summary>Why a single question was rejected. The UI turns the code into a Kazakh message.</summary>
    public enum RejectReason
    {
        NotAnObject,
        MissingId,
        DuplicateId,
        MissingQuestionText,
        BadOptionsCount,
        EmptyOption,
        BadCorrectIndex,
        BadFieldType,
    }

    public sealed class RejectedQuestion
    {
        public RejectedQuestion(int index, string? id, RejectReason reason, string detail)
        {
            Index = index;
            Id = id;
            Reason = reason;
            Detail = detail;
        }

        /// <summary>0-based position in the "questions" array.</summary>
        public int Index { get; }
        public string? Id { get; }
        public RejectReason Reason { get; }

        /// <summary>Technical detail (field name and so on), not translated.</summary>
        public string Detail { get; }
    }

    public enum LoadFailure
    {
        None,
        FileNotFound,
        NotJson,
        NoQuestionsArray,
        NoValidQuestions,
    }

    public sealed class QuestionLoadResult
    {
        public QuestionLoadResult(QuestionBank bank, IReadOnlyList<RejectedQuestion> rejected, LoadFailure failure, string failureDetail)
        {
            Bank = bank;
            Rejected = rejected;
            Failure = failure;
            FailureDetail = failureDetail;
        }

        public QuestionBank Bank { get; }
        public IReadOnlyList<RejectedQuestion> Rejected { get; }
        public LoadFailure Failure { get; }
        public string FailureDetail { get; }
        public bool Success => Failure == LoadFailure.None;
        public int AcceptedCount => Bank.Count;
    }

    /// <summary>
    /// Reads questions.json and checks every question by hand against the documented schema.
    /// Bad questions are skipped and reported; one bad question never fails the whole file.
    /// </summary>
    public static class QuestionLoader
    {
        public const int MinOptions = 3;
        public const int MaxOptions = 6;

        public static QuestionLoadResult LoadFile(string path)
        {
            if (!File.Exists(path))
                return Fail(LoadFailure.FileNotFound, Path.GetFileName(path));
            using var stream = File.OpenRead(path);
            return Load(stream);
        }

        public static QuestionLoadResult Load(Stream stream)
        {
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(stream, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            }
            catch (JsonException ex)
            {
                return Fail(LoadFailure.NotJson, ex.Message);
            }

            using (doc)
                return Load(doc.RootElement);
        }

        public static QuestionLoadResult LoadString(string json)
        {
            using var ms = new MemoryStream(Encoding.UTF8.GetBytes(json));
            return Load(ms);
        }

        private static QuestionLoadResult Load(JsonElement root)
        {
            JsonElement array;
            string pddEdition = "";
            string schema = "";
            if (root.ValueKind == JsonValueKind.Array)
            {
                array = root;
            }
            else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("questions", out array) && array.ValueKind == JsonValueKind.Array)
            {
                pddEdition = GetString(root, "pdd_edition") ?? "";
                schema = root.TryGetProperty("schema_version", out var sv) ? sv.ToString() : "";
            }
            else
            {
                return Fail(LoadFailure.NoQuestionsArray, "");
            }

            var questions = new List<Question>();
            var rejected = new List<RejectedQuestion>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int index = 0;
            foreach (var el in array.EnumerateArray())
            {
                var q = TryParse(el, index, seen, out var reject);
                if (q != null)
                {
                    questions.Add(q);
                    seen.Add(q.Id);
                }
                else if (reject != null)
                {
                    rejected.Add(reject);
                }
                index++;
            }

            if (string.IsNullOrEmpty(pddEdition))
                pddEdition = questions.Select(q => q.PddEdition).FirstOrDefault(e => !string.IsNullOrEmpty(e)) ?? "";

            var bank = new QuestionBank(questions, pddEdition, schema);
            if (questions.Count == 0)
                return new QuestionLoadResult(bank, rejected, LoadFailure.NoValidQuestions, "");
            return new QuestionLoadResult(bank, rejected, LoadFailure.None, "");
        }

        private static Question? TryParse(JsonElement el, int index, HashSet<string> seen, out RejectedQuestion? reject)
        {
            reject = null;
            if (el.ValueKind != JsonValueKind.Object)
            {
                reject = new RejectedQuestion(index, null, RejectReason.NotAnObject, el.ValueKind.ToString());
                return null;
            }

            var id = GetString(el, "id")?.Trim();
            if (string.IsNullOrEmpty(id))
            {
                reject = new RejectedQuestion(index, null, RejectReason.MissingId, "id");
                return null;
            }
            if (seen.Contains(id!))
            {
                reject = new RejectedQuestion(index, id, RejectReason.DuplicateId, id!);
                return null;
            }

            var text = GetString(el, "question")?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                reject = new RejectedQuestion(index, id, RejectReason.MissingQuestionText, "question");
                return null;
            }

            if (!el.TryGetProperty("options", out var optsEl) || optsEl.ValueKind != JsonValueKind.Array)
            {
                reject = new RejectedQuestion(index, id, RejectReason.BadOptionsCount, "options");
                return null;
            }
            var options = new List<string>();
            foreach (var o in optsEl.EnumerateArray())
            {
                if (o.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(o.GetString()))
                {
                    reject = new RejectedQuestion(index, id, RejectReason.EmptyOption, "options[" + options.Count + "]");
                    return null;
                }
                options.Add(o.GetString()!.Trim());
            }
            if (options.Count < MinOptions || options.Count > MaxOptions)
            {
                reject = new RejectedQuestion(index, id, RejectReason.BadOptionsCount, options.Count.ToString());
                return null;
            }

            if (!el.TryGetProperty("correct", out var correctEl) || correctEl.ValueKind != JsonValueKind.Number || !correctEl.TryGetInt32(out var correct))
            {
                reject = new RejectedQuestion(index, id, RejectReason.BadCorrectIndex, "correct");
                return null;
            }
            if (correct < 0 || correct >= options.Count)
            {
                reject = new RejectedQuestion(index, id, RejectReason.BadCorrectIndex, correct.ToString());
                return null;
            }

            int difficulty = 1;
            if (el.TryGetProperty("difficulty", out var dEl))
            {
                if (dEl.ValueKind != JsonValueKind.Number || !dEl.TryGetInt32(out difficulty))
                {
                    reject = new RejectedQuestion(index, id, RejectReason.BadFieldType, "difficulty");
                    return null;
                }
                difficulty = Math.Max(1, Math.Min(3, difficulty));
            }

            if (!TryGetStringList(el, "sign_codes", out var signCodes) || !TryGetStringList(el, "applies_to", out var appliesTo))
            {
                reject = new RejectedQuestion(index, id, RejectReason.BadFieldType, "sign_codes/applies_to");
                return null;
            }

            if (!TryGetFigures(el, out var figures))
            {
                reject = new RejectedQuestion(index, id, RejectReason.BadFieldType, "figures");
                return null;
            }
            bool shuffleOptions = !(el.TryGetProperty("shuffle_options", out var shEl) && shEl.ValueKind == JsonValueKind.False);

            var topic = GetString(el, "topic")?.Trim();
            if (string.IsNullOrEmpty(topic)) topic = "other";

            return new Question(
                id!,
                topic!,
                GetString(el, "qtype") ?? "",
                text!,
                options,
                correct,
                GetString(el, "explanation") ?? "",
                GetString(el, "rule_ref") ?? "",
                difficulty,
                signCodes,
                GetBool(el, "needs_image"),
                appliesTo.Count == 0 ? new[] { "all" } : (IReadOnlyList<string>)appliesTo,
                (GetString(el, "status") ?? "ok").Trim(),
                GetBool(el, "native_reviewed"),
                GetString(el, "pdd_edition") ?? "",
                (GetString(el, "source_doc") ?? "").Trim(),
                figures,
                shuffleOptions);
        }

        /// <summary>"figures": up to 4 objects {label, kind, ref} with distinct labels. Missing or null = none.</summary>
        internal static bool TryGetFigures(JsonElement el, out List<QuestionFigure> list)
        {
            list = new List<QuestionFigure>();
            if (!el.TryGetProperty("figures", out var p) || p.ValueKind == JsonValueKind.Null) return true;
            if (p.ValueKind != JsonValueKind.Array) return false;
            var labels = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in p.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) return false;
                var f = new QuestionFigure(
                    (GetString(item, "label") ?? "").Trim(), (GetString(item, "kind") ?? "").Trim(), (GetString(item, "ref") ?? "").Trim());
                if (!f.IsValid || !labels.Add(f.Label)) return false;
                list.Add(f);
            }
            return list.Count <= QuestionFigure.MaxCount;
        }

        private static string? GetString(JsonElement el, string name)
            => el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

        private static bool GetBool(JsonElement el, string name)
            => el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;

        private static bool TryGetStringList(JsonElement el, string name, out List<string> list)
        {
            list = new List<string>();
            if (!el.TryGetProperty(name, out var p) || p.ValueKind == JsonValueKind.Null) return true;
            if (p.ValueKind != JsonValueKind.Array) return false;
            foreach (var item in p.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String) return false;
                var s = item.GetString()!.Trim();
                if (s.Length > 0) list.Add(s);
            }
            return true;
        }

        private static QuestionLoadResult Fail(LoadFailure failure, string detail)
            => new QuestionLoadResult(QuestionBank.Empty, Array.Empty<RejectedQuestion>(), failure, detail);
    }
}
