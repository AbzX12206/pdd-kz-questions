using System;
using System.IO;

namespace PddTest.Core.Storage
{
    /// <summary>Layout of the user data folder (%APPDATA%\PDDTest).</summary>
    public sealed class AppPaths
    {
        public AppPaths(string root)
        {
            Root = Path.GetFullPath(root);
        }

        public static AppPaths ForCurrentUser()
            => new AppPaths(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PDDTest"));

        public string Root { get; }
        public string Database => Path.Combine(Root, "progress.db");
        public string MediaDir => Path.Combine(Root, "media");
        public string ThumbsDir => Path.Combine(MediaDir, "thumbs");
        public string MediaIndex => Path.Combine(Root, "media_index.json");
        public string BackupsDir => Path.Combine(Root, "backups");
        public string LogsDir => Path.Combine(Root, "logs");

        /// <summary>A database imported by the user ("Сұрақтар базасын жаңарту") replaces the bundled one.</summary>
        public string UserQuestions => Path.Combine(Root, "questions.json");

        /// <summary>Copy of the question editor's changes (the tables in progress.db are the main store).</summary>
        public string UserEdits => Path.Combine(Root, "user_questions.json");

        public void EnsureCreated()
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(MediaDir);
            Directory.CreateDirectory(ThumbsDir);
            Directory.CreateDirectory(BackupsDir);
            Directory.CreateDirectory(LogsDir);
        }
    }
}
