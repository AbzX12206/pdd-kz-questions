using System;
using System.Collections.Generic;
using System.Linq;

namespace PddTest.Core.Questions
{
    /// <summary>Loaded question database with lookup by id and by topic.</summary>
    public sealed class QuestionBank
    {
        private readonly Dictionary<string, Question> _byId;

        public QuestionBank(IReadOnlyList<Question> questions, string pddEdition, string schemaVersion)
        {
            Questions = questions ?? throw new ArgumentNullException(nameof(questions));
            PddEdition = pddEdition ?? "";
            SchemaVersion = schemaVersion ?? "";
            _byId = new Dictionary<string, Question>(StringComparer.Ordinal);
            foreach (var q in questions) _byId[q.Id] = q;
            Topics = questions.Select(q => q.Topic).Distinct(StringComparer.Ordinal).ToList();
            OkQuestions = questions.Where(q => q.IsOk).ToList();
        }

        public static QuestionBank Empty { get; } = new QuestionBank(Array.Empty<Question>(), "", "");

        public IReadOnlyList<Question> Questions { get; }

        /// <summary>Questions with status "ok" (the only ones used in exams and practice).</summary>
        public IReadOnlyList<Question> OkQuestions { get; }

        /// <summary>Topics in order of first appearance in the file.</summary>
        public IReadOnlyList<string> Topics { get; }

        public string PddEdition { get; }
        public string SchemaVersion { get; }
        public int Count => Questions.Count;

        public Question? Find(string id) => id != null && _byId.TryGetValue(id, out var q) ? q : null;

        public bool Contains(string id) => id != null && _byId.ContainsKey(id);

        public IEnumerable<Question> ByTopic(string topic) => Questions.Where(q => q.Topic == topic);
    }
}
