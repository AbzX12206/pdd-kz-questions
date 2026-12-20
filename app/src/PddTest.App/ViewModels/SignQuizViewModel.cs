using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Signs;

namespace PddTest.App.ViewModels
{
    public enum SignQuizStart
    {
        Practice,
        Errors,
    }

    public sealed partial class SignOptionViewModel : ObservableObject
    {
        [ObservableProperty] private OptionState _state = OptionState.Normal;

        public SignOptionViewModel(int index, SignRecord record, ImageSource? image, bool showImage)
        {
            Index = index;
            Record = record;
            Image = image;
            ShowImage = showImage;
        }

        public int Index { get; }
        public string Number => (Index + 1).ToString();
        public SignRecord Record { get; }
        public ImageSource? Image { get; }
        public bool ShowImage { get; }
        public bool ShowText => !ShowImage;
        public string Text => Record.Name;

        /// <summary>For name options the name; for picture options "Сурет N" (the picture's own name would give the answer away).</summary>
        public string AutomationName => ShowImage ? Loc.Format("S.SignQuiz.PictureOption", Number) : Loc.Format("S.SignQuiz.TextOption", Number, Text);
    }

    /// <summary>"Белгіні тап": the sign is shown and the name is chosen, or the other way round.</summary>
    public sealed partial class SignQuizViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private IReadOnlyList<SignTask> _tasks = Array.Empty<SignTask>();
        private SignQuizStart _start = SignQuizStart.Practice;

        [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSetup), nameof(IsRunning), nameof(IsFinished))] private int _phase; // 0 setup, 1 running, 2 finished
        [ObservableProperty] private int _optionCount = 4;
        [ObservableProperty] private int _index;
        [ObservableProperty] private string _progressText = "";
        [ObservableProperty] private string _promptText = "";
        [ObservableProperty] private ImageSource? _promptImage;
        [ObservableProperty] private string _promptImageName = "";
        [ObservableProperty] private bool _showPromptImage;
        [ObservableProperty] private bool _answered;
        [ObservableProperty] private bool _lastCorrect;
        [ObservableProperty] private string _feedbackText = "";
        [ObservableProperty] private int _correct;
        [ObservableProperty] private string _resultText = "";
        [ObservableProperty] private string _setupText = "";
        [ObservableProperty] private bool _canStart;
        [ObservableProperty] private int _due;
        [ObservableProperty] private string _title = "";

        public SignQuizViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
        }

        public override Section Section => _start == SignQuizStart.Errors ? Section.Errors : Section.Practice;

        public bool IsSetup => Phase == 0;
        public bool IsRunning => Phase == 1;
        public bool IsFinished => Phase == 2;

        public ObservableCollection<SignOptionViewModel> Options { get; } = new ObservableCollection<SignOptionViewModel>();

        public IReadOnlyList<int> OptionCounts { get; } = Enumerable.Range(SignQuizBuilder.MinOptions, SignQuizBuilder.MaxOptions - SignQuizBuilder.MinOptions + 1).ToList();

        public void Configure(SignQuizStart start) => _start = start;

        public override Task OnNavigatedTo()
        {
            Title = Loc.Get(_start == SignQuizStart.Errors ? "S.SignQuiz.TitleErrors" : "S.SignQuiz.Title");
            int eligible = _state.SignStudy.EligibleCount;
            Due = _state.SignStudy.DueItems().Count;
            if (_start == SignQuizStart.Errors)
            {
                CanStart = Due > 0;
                SetupText = Due > 0 ? Loc.Format("S.SignQuiz.DueCount", Due) : Loc.Get("S.SignQuiz.NoneDue");
            }
            else
            {
                CanStart = eligible > 0;
                SetupText = eligible > 0 ? Loc.Format("S.SignQuiz.Eligible", eligible) : Loc.Get("S.SignQuiz.NoneVerified");
            }
            Phase = 0;
            return Task.CompletedTask;
        }

        [RelayCommand]
        private void SetOptions(int n) => OptionCount = n;

        [RelayCommand]
        private void Start()
        {
            if (!CanStart) return;
            _tasks = _start == SignQuizStart.Errors
                ? _state.SignStudy.CreateErrors(OptionCount)
                : _state.SignStudy.CreatePractice(OptionCount, 20);
            if (_tasks.Count == 0)
            {
                CanStart = false;
                SetupText = Loc.Get("S.SignQuiz.NoneVerified");
                return;
            }
            Correct = 0;
            Index = 0;
            Phase = 1;
            ShowTask();
        }

        /// <summary>Screenshot runs only: starts with fixed tasks so that both task types can be shown.</summary>
        internal void StartWith(IReadOnlyList<SignTask> tasks)
        {
            _tasks = tasks;
            Correct = 0;
            Index = 0;
            Phase = 1;
            ShowTask();
        }

        private SignTask Current => _tasks[Index];

        private void ShowTask()
        {
            var t = Current;
            Answered = false;
            FeedbackText = "";
            ProgressText = Loc.Format("S.SignQuiz.Progress", Index + 1, _tasks.Count);
            bool pictureFirst = t.Type == SignTaskType.PictureToName;
            ShowPromptImage = pictureFirst;
            PromptImage = pictureFirst ? _state.SignImages.Get(t.Answer) : null;
            // The picture's accessible name must not give the answer away.
            PromptImageName = Loc.Get("S.SignQuiz.PromptPicture");
            PromptText = pictureFirst ? Loc.Get("S.SignQuiz.AskName") : Loc.Format("S.SignQuiz.AskPicture", t.Answer.Name);
            Options.Clear();
            for (int i = 0; i < t.Options.Count; i++)
            {
                var r = t.Options[i];
                Options.Add(new SignOptionViewModel(i, r, pictureFirst ? null : _state.SignImages.Get(r), !pictureFirst));
            }
        }

        [RelayCommand]
        private void Choose(SignOptionViewModel? option)
        {
            if (option == null || !IsRunning || Answered) return;
            bool ok;
            try
            {
                ok = _state.SignStudy.Answer(Current, option.Index);
            }
            catch (Exception ex)
            {
                _state.Log.Error("Sign answer could not be saved", ex);
                ok = option.Record.Key == Current.Answer.Key;
            }
            Answered = true;
            LastCorrect = ok;
            if (ok) Correct++;
            foreach (var o in Options)
            {
                if (o.Record.Key == Current.Answer.Key) o.State = OptionState.Correct;
                else if (o == option) o.State = OptionState.Wrong;
            }
            FeedbackText = ok
                ? Loc.Format("S.SignQuiz.Right", Current.Answer.Code, Current.Answer.Name)
                : Loc.Format("S.SignQuiz.Wrong", Current.Answer.Code, Current.Answer.Name);
        }

        /// <summary>Only after the answer: the report names the sign.</summary>
        [RelayCommand]
        private void ReportSign()
        {
            if (IsRunning && Answered) _main.Reporter.Report(Current.Answer, t => _main.ShowToast(t));
        }

        [RelayCommand]
        private void Next()
        {
            if (!IsRunning || !Answered) return;
            if (Index + 1 < _tasks.Count)
            {
                Index++;
                ShowTask();
                return;
            }
            Phase = 2;
            ResultText = Loc.Format("S.SignQuiz.Result", Correct, _tasks.Count);
            Due = _state.SignStudy.DueItems().Count;
        }

        [RelayCommand]
        private void Again()
        {
            _start = SignQuizStart.Practice;
            _ = OnNavigatedTo();
            Start();
        }

        [RelayCommand]
        private void ReviewErrors()
        {
            _start = SignQuizStart.Errors;
            _ = OnNavigatedTo();
            Start();
        }

        [RelayCommand]
        private Task Close() => _main.NavigateSection(_start == SignQuizStart.Errors ? Section.Errors : Section.Practice);

        public override bool HandleKey(Key key, ModifierKeys modifiers)
        {
            if (modifiers != ModifierKeys.None) return false;
            if (key == Key.Enter || key == Key.Space)
            {
                if (IsSetup) Start();
                else if (IsRunning && Answered) Next();
                else if (IsFinished) Close();
                return true;
            }
            int n = key >= Key.D1 && key <= Key.D6 ? key - Key.D1 : key >= Key.NumPad1 && key <= Key.NumPad6 ? key - Key.NumPad1 : -1;
            if (n < 0) return false;
            if (IsSetup)
            {
                if (n + 1 >= SignQuizBuilder.MinOptions) OptionCount = n + 1;
                return true;
            }
            if (IsRunning && !Answered && n < Options.Count)
            {
                Choose(Options[n]);
                return true;
            }
            return false;
        }
    }
}
