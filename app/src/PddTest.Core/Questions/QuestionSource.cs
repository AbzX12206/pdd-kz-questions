using System;
using System.IO;
using System.Linq;
using PddTest.Core.Common;

namespace PddTest.Core.Questions
{
    public enum QuestionOrigin
    {
        Bundled,
        UserUpdate,
    }

    /// <summary>Report shown before an update is applied.</summary>
    public sealed class UpdatePreview
    {
        public UpdatePreview(string candidatePath, QuestionLoadResult result, int removedIds, int addedIds)
        {
            CandidatePath = candidatePath;
            Result = result;
            RemovedIds = removedIds;
            AddedIds = addedIds;
        }

        public string CandidatePath { get; }
        public QuestionLoadResult Result { get; }

        /// <summary>Ids of the current base that the new file no longer has (their progress stays stored, hidden).</summary>
        public int RemovedIds { get; }

        public int AddedIds { get; }
        public bool CanApply => Result.Success;
    }

    /// <summary>
    /// Chooses the question file: the user's updated copy in %APPDATA%\PDDTest if it loads, otherwise the
    /// bundled Data\questions.json next to the executable.
    /// </summary>
    public sealed class QuestionSource
    {
        private readonly string _bundledPath;
        private readonly string _userPath;
        private readonly ILog _log;

        public QuestionSource(string bundledPath, string userPath, ILog log)
        {
            _bundledPath = bundledPath;
            _userPath = userPath;
            _log = log;
        }

        public QuestionOrigin Origin { get; private set; }
        public DateTime LoadedAt { get; private set; }
        public QuestionLoadResult? Current { get; private set; }

        /// <summary>Date the file in use was written (the "loaded" date shown in "Қолданба туралы").</summary>
        public DateTime FileDate { get; private set; }

        public QuestionLoadResult Load()
        {
            if (File.Exists(_userPath))
            {
                var user = QuestionLoader.LoadFile(_userPath);
                if (user.Success)
                {
                    Set(user, QuestionOrigin.UserUpdate, _userPath);
                    return user;
                }
                _log.Warn("User question file failed to load (" + user.Failure + "), using the bundled one");
            }
            var bundled = QuestionLoader.LoadFile(_bundledPath);
            Set(bundled, QuestionOrigin.Bundled, _bundledPath);
            return bundled;
        }

        public UpdatePreview Preview(string candidatePath)
        {
            var result = QuestionLoader.LoadFile(candidatePath);
            var currentIds = Current?.Bank.Questions.Select(q => q.Id).ToList() ?? new System.Collections.Generic.List<string>();
            var removed = currentIds.Count(id => !result.Bank.Contains(id));
            var added = result.Bank.Questions.Count(q => Current == null || !Current.Bank.Contains(q.Id));
            return new UpdatePreview(candidatePath, result, removed, added);
        }

        /// <summary>Copies the checked file into the user folder and switches to it.</summary>
        public QuestionLoadResult Apply(UpdatePreview preview)
        {
            if (!preview.CanApply) throw new InvalidOperationException("The file did not pass the check.");
            Directory.CreateDirectory(Path.GetDirectoryName(_userPath)!);
            var tmp = _userPath + ".tmp";
            File.Copy(preview.CandidatePath, tmp, true);
            if (File.Exists(_userPath)) File.Delete(_userPath);
            File.Move(tmp, _userPath);
            var loaded = QuestionLoader.LoadFile(_userPath);
            Set(loaded, QuestionOrigin.UserUpdate, _userPath);
            return loaded;
        }

        /// <summary>Removes the user's copy and goes back to the bundled base.</summary>
        public QuestionLoadResult ResetToBundled()
        {
            if (File.Exists(_userPath)) File.Delete(_userPath);
            return Load();
        }

        private void Set(QuestionLoadResult r, QuestionOrigin origin, string path)
        {
            Current = r;
            Origin = origin;
            LoadedAt = DateTime.Now;
            FileDate = File.Exists(path) ? File.GetLastWriteTime(path) : DateTime.Now;
        }
    }
}
