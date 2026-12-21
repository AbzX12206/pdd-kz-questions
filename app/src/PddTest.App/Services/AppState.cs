using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using PddTest.Core.Common;
using PddTest.Core.Editing;
using PddTest.Core.Media;
using PddTest.Core.Options;
using PddTest.Core.Questions;
using PddTest.Core.Rules;
using PddTest.Core.Sessions;
using PddTest.Core.Scenes;
using PddTest.Core.Signs;
using PddTest.Core.Storage;

namespace PddTest.App.Services
{
    /// <summary>Shared application state: storage, the current question base, settings and media.</summary>
    public sealed class AppState : ObservableObject
    {
        private QuestionSearch? _search;
        private HashSet<string> _withMedia = new HashSet<string>(StringComparer.Ordinal);
        private HashSet<string> _withPicture = new HashSet<string>(StringComparer.Ordinal);

        public AppState(AppPaths paths, ILog log, ProgressStore store, string bundledDataDir, IImageProcessor images)
        {
            Paths = paths;
            Log = log;
            Store = store;
            DataDir = bundledDataDir;
            Settings = store.LoadSettings();
            Source = new QuestionSource(Path.Combine(bundledDataDir, "questions.json"), paths.UserQuestions, log);
            Config = DataConfig.LoadFile(Path.Combine(bundledDataDir, "config.json"));
            Topics = TopicNames.LoadFile(Path.Combine(bundledDataDir, "topics_kk.json"), log);
            Shuffler = BuildShuffler();
            Media = new MediaLibrary(paths, store, images, log);
            Media.Changed += (_, __) => RefreshMediaSet();
            Edits = new QuestionEditService(store, paths.UserEdits, SystemClock.Instance, log);
            Study = new StudyService(() => Bank, store, () => Settings, () => Shuffler, () => Config.TopicWeights, SystemClock.Instance);
            SignImages = new SignImages(bundledDataDir, log);
            SignStudy = new SignStudyService(() => Signs, store, SystemClock.Instance);
        }

        private SignCatalog? _signs;

        /// <summary>Road signs and markings (Data\signs.json), loaded on first use.</summary>
        public SignCatalog Signs => _signs ??= SignCatalog.LoadFile(Path.Combine(DataDir, "signs.json"), Log);

        /// <summary>Screenshot runs only: replaces the catalog with demo data (see ScreenshotRunner).</summary>
        internal void UseSignsForScreenshots(SignCatalog catalog) => _signs = catalog;

        private SceneCatalog? _scenes;

        /// <summary>Drawn road situations (Data\scenes\index.json); only verified ones are shown.</summary>
        public SceneCatalog Scenes => _scenes ??= SceneCatalog.LoadFile(Path.Combine(DataDir, "scenes", "index.json"), Log);

        /// <summary>The verified scene of a question, or null.</summary>
        public SceneEntry? SceneFor(Question q) => Scenes.For(q.Id);

        /// <summary>
        /// The numbered pictures of a question ("figures"): a verified scene or a verified sign or marking picture for
        /// each. Empty if the question has none or if any of them cannot be shown: the options refer to the pictures
        /// by number, so a partial set would mislead.
        /// </summary>
        public IReadOnlyList<(QuestionFigure Figure, SceneEntry? Scene, SignRecord? Sign)> FiguresFor(Question q)
        {
            var list = new List<(QuestionFigure, SceneEntry?, SignRecord?)>();
            foreach (var f in q.Figures)
            {
                if (f.Kind == "scene")
                {
                    var e = Scenes.ById(f.Ref);
                    if (e == null) return Array.Empty<(QuestionFigure, SceneEntry?, SignRecord?)>();
                    list.Add((f, e, null));
                }
                else
                {
                    var r = Signs.Find(f.Kind == "sign" ? SignKind.Sign : SignKind.Marking, f.Ref);
                    if (r == null || !r.IsUsable) return Array.Empty<(QuestionFigure, SceneEntry?, SignRecord?)>();
                    list.Add((f, null, r));
                }
            }
            return list;
        }

        public SignImages SignImages { get; }
        public SignStudyService SignStudy { get; }

        /// <summary>Verified sign pictures shown with a question when it has no media of the user's own.</summary>
        public IReadOnlyList<SignRecord> SignPicturesFor(Question q, bool hasUserMedia) => Signs.PicturesToShow(q, hasUserMedia);

        public AppPaths Paths { get; }
        public ILog Log { get; }
        public ProgressStore Store { get; }
        public string DataDir { get; }
        public QuestionSource Source { get; }
        public DataConfig Config { get; }
        public TopicNames Topics { get; }
        public MediaLibrary Media { get; }
        public StudyService Study { get; }
        public AppSettings Settings { get; private set; }
        public OptionShuffler Shuffler { get; private set; }
        /// <summary>
        /// The question set every mode uses: source base + the user's overrides + own questions − hidden.
        /// The source base (<see cref="SourceBank"/>) is never changed.
        /// </summary>
        public QuestionBank Bank { get; private set; } = QuestionBank.Empty;

        public QuestionBank SourceBank => Merged.Source;
        public MergeResult Merged { get; private set; } = QuestionMerger.Merge(QuestionBank.Empty, Array.Empty<QuestionEdit>(), Array.Empty<string>());
        public QuestionEditService Edits { get; }

        private PddText? _pddText;

        /// <summary>Official Kazakh text of the Rules (Data\pdd_text_kk.md), loaded on first use.</summary>
        public PddText PddText => _pddText ??= LoadPddText();

        private PddDocument? _pddDocument;

        /// <summary>The text split into blocks for «ПДД мәтіні» (built on first use).</summary>
        public PddDocument PddDocument => _pddDocument ??= PddDocument.From(PddText);

        public QuestionValidator Validator => new QuestionValidator(Shuffler, PddText);

        public EditKind EditKindOf(string id) => Merged.KindOf(id);
        public QuestionLoadResult? LoadResult { get; private set; }

        /// <summary>True when the low-end mode is on (explicitly or detected).</summary>
        public bool LowEndActive { get; set; }

        public event EventHandler? BankChanged;
        public event EventHandler? SettingsChanged;
        public event EventHandler? MediaChanged;

        public QuestionSearch Search => _search ??= new QuestionSearch(Bank);

        public ISet<string> QuestionsWithMedia => _withMedia;

        /// <summary>
        /// Questions with a picture of their situation: media of the user's own or a verified scene.
        /// These do not count as "without a picture" (exam pool, editor filter, media library list).
        /// </summary>
        public ISet<string> QuestionsWithPicture => _withPicture;

        public static string AppVersion
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return v == null ? "0.5.0" : v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        /// <summary>Kazakh topic name; never the key.</summary>
        public string TopicName(string topic) => Topics.Display(topic, Bank, Loc.Get("S.Topic.Fallback"));

        /// <summary>Short Kazakh topic name for menus, lists and charts; never the key.</summary>
        public string TopicShortName(string topic) => Topics.DisplayShort(topic, Bank, Loc.Get("S.Topic.Fallback"));

        public QuestionLoadResult LoadQuestions()
        {
            var r = Source.Load();
            SetBank(r);
            RefreshMediaSet();
            foreach (var missing in Topics.Missing(Bank))
                TopicName(missing); // logs a warning once per topic without a name
            return r;
        }

        public void SetBank(QuestionLoadResult r)
        {
            LoadResult = r;
            ApplyEdits(r.Bank);
        }

        /// <summary>Re-reads the editor's changes (after a save, revert, hide or import) and rebuilds <see cref="Bank"/>.</summary>
        public void RefreshEdits() => ApplyEdits(Merged.Source);

        private void ApplyEdits(QuestionBank source)
        {
            try
            {
                Merged = Edits.Merge(source);
            }
            catch (Exception ex)
            {
                Log.Error("Question edits could not be applied, using the source base", ex);
                Merged = QuestionMerger.Merge(source, Array.Empty<QuestionEdit>(), Array.Empty<string>());
            }
            Bank = Merged.Bank;
            _search = null;
            BankChanged?.Invoke(this, EventArgs.Empty);
        }

        private PddText LoadPddText()
        {
            try
            {
                return PddText.Load(Path.Combine(DataDir, "pdd_text_kk.md"));
            }
            catch (Exception ex)
            {
                Log.Error("pdd_text_kk.md could not be read", ex);
                return PddText.Empty;
            }
        }

        public void SaveSettings(AppSettings s)
        {
            s.Normalize();
            Settings = s;
            Store.SaveSettings(s);
            Shuffler = BuildShuffler();
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        public IReadOnlyList<string> DefaultMarkers => Config.PinnedMarkers;

        private OptionShuffler BuildShuffler()
            => new OptionShuffler(Settings.PinnedMarkers != null && Settings.PinnedMarkers.Count > 0 ? Settings.PinnedMarkers : Config.PinnedMarkers);

        public void RefreshMediaSet()
        {
            _withMedia = Store.QuestionIdsWithMedia();
            var withPicture = new HashSet<string>(_withMedia, StringComparer.Ordinal);
            withPicture.UnionWith(Scenes.VerifiedQuestionIds);
            // A question whose numbered pictures can all be shown has a picture too.
            foreach (var q in Bank.Questions)
                if (q.Figures.Count > 0 && FiguresFor(q).Count == q.Figures.Count) withPicture.Add(q.Id);
            _withPicture = withPicture;
            MediaChanged?.Invoke(this, EventArgs.Empty);
        }

        public long MaxMediaBytes => Settings.MaxMediaMegabytes * 1024L * 1024L;

        public string ModeTitle(QuizMode mode) => mode switch
        {
            QuizMode.Exam => Loc.Get("S.Mode.Exam"),
            QuizMode.Practice => Loc.Get("S.Mode.Practice"),
            QuizMode.Errors => Loc.Get("S.Mode.Errors"),
            QuizMode.Marathon => Loc.Get("S.Mode.Marathon"),
            QuizMode.Favorites => Loc.Get("S.Mode.Favorites"),
            QuizMode.Search => Loc.Get("S.Mode.Search"),
            _ => Loc.Get("S.Mode.Review"),
        };

        public IEnumerable<Question> QuestionsWithoutImage()
            => Bank.Questions.Where(q => Signs.IsWithoutImage(q, _withPicture.Contains(q.Id)));
    }
}
