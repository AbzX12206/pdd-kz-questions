using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using PddTest.App.Services;
using PddTest.Core.Sessions;

namespace PddTest.App.ViewModels
{
    public sealed partial class MainViewModel : ObservableObject
    {
        private readonly IServiceProvider _services;
        private readonly DispatcherTimer _toastTimer;
        private PageViewModel? _previous;

        [ObservableProperty] private PageViewModel? _currentPage;
        [ObservableProperty] private Section _currentSection = Section.Home;
        [ObservableProperty] private bool _isLoading = true;
        [ObservableProperty] private string? _loadError;
        [ObservableProperty] private bool _navCollapsed;
        [ObservableProperty] private string? _imageViewerPath;
        [ObservableProperty] private bool _keyboardHelpVisible;
        [ObservableProperty] private string? _toastText;
        [ObservableProperty] private bool _toastHasUndo;

        private Action? _toastUndo;

        public MainViewModel(IServiceProvider services, AppState state, DialogService dialogs)
        {
            _services = services;
            State = state;
            Dialogs = dialogs;
            Reporter = new IssueReporter(state, dialogs);
            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            _toastTimer.Tick += (_, __) => HideToast();
        }

        public AppState State { get; }
        public DialogService Dialogs { get; }

        /// <summary>«Қате туралы хабарлау» for questions and signs.</summary>
        public IssueReporter Reporter { get; }

        public string AppTitle => Loc.Get("S.App.Title");

        /// <summary>Opens a page of the given type, optionally configuring it first.</summary>
        public async Task<T> Navigate<T>(Action<T>? init = null) where T : PageViewModel
        {
            var page = _services.GetRequiredService<T>();
            init?.Invoke(page);
            await Show(page);
            return page;
        }

        public async Task Show(PageViewModel page)
        {
            if (CurrentPage != null)
            {
                CurrentPage.OnNavigatedFrom();
                // A quiz, and the rules text opened from a page (it returns there itself), are not pages to go back to.
                if (!(CurrentPage is QuizViewModel) && !(CurrentPage is PddTextViewModel r && r.CanGoBack)) _previous = CurrentPage;
            }
            CurrentPage = page;
            CurrentSection = page.Section;
            try
            {
                await page.OnNavigatedTo();
            }
            catch (Exception ex)
            {
                State.Log.Error("Page failed to open: " + page.GetType().Name, ex);
                page.ErrorText = Loc.Get("S.Error.PageLoad");
            }
        }

        /// <summary>Back from a quiz to the page it was started from.</summary>
        public Task GoBack()
        {
            if (_previous != null)
            {
                var p = _previous;
                _previous = null;
                return Show(p);
            }
            return NavigateSection(Section.Home);
        }

        [RelayCommand]
        public async Task NavigateSection(Section section)
        {
            KeyboardHelpVisible = false;
            ImageViewerPath = null;
            switch (section)
            {
                case Section.Home: await Navigate<HomeViewModel>(); break;
                case Section.Exam: await Navigate<ExamStartViewModel>(); break;
                case Section.Practice: await Navigate<PracticeSetupViewModel>(); break;
                case Section.Errors: await Navigate<ErrorsViewModel>(); break;
                case Section.Favorites: await Navigate<FavoritesViewModel>(); break;
                case Section.Stats: await Navigate<StatsViewModel>(); break;
                case Section.Media: await Navigate<MediaLibraryViewModel>(); break;
                case Section.Settings: await Navigate<SettingsViewModel>(); break;
                case Section.Search: await Navigate<SearchViewModel>(); break;
                case Section.Editor: await Navigate<EditorListViewModel>(); break;
                case Section.Signs: await Navigate<SignsViewModel>(); break;
                case Section.PddText: await Navigate<PddTextViewModel>(); break;
                case Section.FirstAid: await Navigate<FirstAidViewModel>(); break;
            }
        }

        /// <summary>Starts a quiz screen for a session.</summary>
        public Task<QuizViewModel> StartQuiz(QuizSession session)
            => Navigate<QuizViewModel>(q => q.Load(session));

        [RelayCommand]
        private void ToggleNav()
        {
            NavCollapsed = !NavCollapsed;
            var s = State.Settings.Clone();
            s.NavCollapsed = NavCollapsed;
            State.SaveSettings(s);
        }

        [RelayCommand]
        private void ShowKeyboardHelp() => KeyboardHelpVisible = !KeyboardHelpVisible;

        [RelayCommand]
        private void CloseOverlays()
        {
            KeyboardHelpVisible = false;
            ImageViewerPath = null;
        }

        public void OpenImage(string path) => ImageViewerPath = path;

        /// <summary>Opens «ПДД мәтіні» at a rule_ref; «Артқа» returns to <paramref name="from"/>.</summary>
        public Task OpenRules(string? ruleRef, PageViewModel from)
            => Navigate<PddTextViewModel>(vm => vm.OpenRef(ruleRef, () => Show(from)));

        public void ShowToast(string text, Action? undo = null)
        {
            ToastText = text;
            _toastUndo = undo;
            ToastHasUndo = undo != null;
            _toastTimer.Stop();
            _toastTimer.Interval = TimeSpan.FromSeconds(undo != null ? 15 : 5);
            _toastTimer.Start();
        }

        [RelayCommand]
        private void UndoToast()
        {
            var u = _toastUndo;
            HideToast();
            u?.Invoke();
        }

        [RelayCommand]
        private void HideToast()
        {
            _toastTimer.Stop();
            ToastText = null;
            _toastUndo = null;
            ToastHasUndo = false;
        }

        /// <summary>Global keys first, then the page's own keys.</summary>
        public bool HandleKey(Key key, ModifierKeys mods, bool inTextBox)
        {
            if (key == Key.Escape)
            {
                if (ImageViewerPath != null || KeyboardHelpVisible)
                {
                    CloseOverlays();
                    return true;
                }
                return false;
            }
            if (key == Key.F1)
            {
                ShowKeyboardHelp();
                return true;
            }
            if (key == Key.F && mods == ModifierKeys.Control)
            {
                _ = NavigateSection(Section.Search);
                return true;
            }
            if (inTextBox || IsLoading || ImageViewerPath != null) return false;
            return CurrentPage?.HandleKey(key, mods) ?? false;
        }

        public async Task HandleDrop(string[] files)
        {
            if (CurrentPage == null) return;
            var accepted = await CurrentPage.HandleDrop(files);
            if (!accepted) ShowToast(Loc.Get("S.Media.DropHere"));
        }

        /// <summary>Called once the base is loaded: home page and the "continue exam?" question.</summary>
        public async Task OnLoaded()
        {
            IsLoading = false;
            NavCollapsed = State.Settings.NavCollapsed;
            await NavigateSection(Section.Home);
            if (State.Study.HasActiveExam())
            {
                if (Dialogs.Confirm(Loc.Get("S.Resume.Title"), Loc.Get("S.Resume.Text"), Loc.Get("S.Resume.Continue"), Loc.Get("S.Resume.Discard")))
                {
                    var s = State.Study.RestoreActiveExam();
                    if (s != null) await StartQuiz(s);
                }
                else
                {
                    var s = State.Study.RestoreActiveExam();
                    if (s != null) State.Study.AbandonExam(s);
                    if (CurrentPage is HomeViewModel h) await h.OnNavigatedTo();
                }
            }
            // The question base changed under the user's edits since the last run.
            if (State.Merged.Conflicts.Count > 0 && !(CurrentPage is QuizViewModel))
                EditorDialogs.ResolveConflicts(State, Dialogs);
        }
    }
}
