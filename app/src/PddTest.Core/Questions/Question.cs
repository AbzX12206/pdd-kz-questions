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
            IReadOnlyList<string> appliesTo, string status, bool nativeReviewed, string pddEdition)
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

        /// <summary>Only questions with status "ok" go into exams and practice.</summary>
        public bool IsOk => string.Equals(Status, "ok", StringComparison.Ordinal);

        public override string ToString() => Id;
    }
}
