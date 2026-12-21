using System;
using System.Collections.Generic;

namespace PddTest.Core.Questions
{
    /// <summary>One question from questions.json. Immutable after loading.</summary>
    public sealed class Question
    {
        public Question(
            string id, string topic, string qtype, string text, IReadOnlyList<string> options, int correct,
            string explanation, string ruleRef, int difficulty, IReadOnlyList<string> signCodes, bool needsImage,
            IReadOnlyList<string> appliesTo, string status, bool nativeReviewed, string pddEdition, string sourceDoc = "",
            IReadOnlyList<QuestionFigure>? figures = null, bool shuffleOptions = true)
        {
            Id = id;
            Topic = topic;
            QType = qtype;
            Text = text;
            Options = options;
            Correct = correct;
            Explanation = explanation;
            RuleRef = ruleRef;
            Difficulty = difficulty;
            SignCodes = signCodes;
            NeedsImage = needsImage;
            AppliesTo = appliesTo;
            Status = status;
            NativeReviewed = nativeReviewed;
            PddEdition = pddEdition;
            SourceDoc = sourceDoc ?? "";
            Figures = figures ?? Array.Empty<QuestionFigure>();
            ShuffleOptions = shuffleOptions;
        }

        public string Id { get; }
        public string Topic { get; }
        public string QType { get; }
        public string Text { get; }
        public IReadOnlyList<string> Options { get; }

        /// <summary>Index of the correct option in <see cref="Options"/> (original data order, 0-based).</summary>
        public int Correct { get; }

        public string Explanation { get; }
        public string RuleRef { get; }
        public int Difficulty { get; }
        public IReadOnlyList<string> SignCodes { get; }
        public bool NeedsImage { get; }
        public IReadOnlyList<string> AppliesTo { get; }
        public string Status { get; }
        public bool NativeReviewed { get; }
        public string PddEdition { get; }

        /// <summary>
        /// "source_doc": the document rule_ref points into when it is not the PDD text (first aid questions:
        /// "ҚР ДСМ-269/2020"). Empty for PDD questions.
        /// </summary>
        public string SourceDoc { get; }

        /// <summary>
        /// "figures": pictures the options refer to by number («1-сурет», «2-сурет»), shown side by side with captions.
        /// Empty for ordinary questions.
        /// </summary>
        public IReadOnlyList<QuestionFigure> Figures { get; }

        /// <summary>
        /// "shuffle_options": false when the options name pictures in order («1-сурет», «2-сурет», «екеуінде де»).
        /// Such options are always shown in data order, whatever the user's setting.
        /// </summary>
        public bool ShuffleOptions { get; }

        /// <summary>rule_ref points into another document than the PDD text, so «ПДД мәтіні» cannot open it.</summary>
        public bool HasExternalSource => SourceDoc.Length > 0 || RuleRefFormat.IsExternal(RuleRef);

        /// <summary>Only questions with status "ok" go into exams and practice.</summary>
        public bool IsOk => string.Equals(Status, "ok", StringComparison.Ordinal);

        public override string ToString() => Id;
    }
}
