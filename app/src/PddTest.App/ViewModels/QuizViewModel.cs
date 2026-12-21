using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Common;
using PddTest.Core.Sessions;

namespace PddTest.App.ViewModels
{
    /// <summary>
    /// The question screen for every mode. Exam: timer, navigator, flags, answers can change, no feedback until the end.
    /// Other modes: the first answer is final and the explanation with the rule reference is shown at once.
    /// </summary>
    public sealed partial class QuizViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private readonly DialogService _dialogs;
        private readonly MediaActions _media;
        private readonly DispatcherTimer _timer;
        private readonly DispatcherTimer _noteTimer;
        private QuizSession? _session;
        private int _ticks;
        private bool _finishing;

        [ObservableProperty] private string _modeTitle = "";
        [ObservableProperty] private string _counterText = "";
        [ObservableProperty] private double _progress;
        [ObservableProperty] private string _questionText = "";
        [ObservableProperty] private string _topicName = "";
        [ObservableProperty] private bool _showFeedback;
        [ObservableProperty] private bool _isCorrect;
        [ObservableProperty] private string _feedbackTitle = "";
        [ObservableProperty] private string _explanation = "";
        [ObservableProperty] private string _ruleRefText = "";

        /// <summary>Source of a first aid question (not the PDD text): shown as text, «ПДД мәтіні» cannot open it.</summary>
        [ObservableProperty] private string _sourceRefText = "";
        [ObservableProperty] private bool _isFavorite;
        [ObservableProperty] private bool _isFlagged;
        [ObservableProperty] private string _timerText = "";
        [ObservableProperty] private string _timerAutomationName = "";
        [ObservableProperty] private bool _timerWarning;
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowMediaPanel))] private bool _hasMedia;
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowMediaPanel))] private bool _showSignPictures;
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowMediaPanel), nameof(ShowScene))] private System.Windows.Media.ImageSource? _scenePicture;

        /// <summary>A verified scene of the road situation (only when the user has no media of their own).</summary>
        public bool ShowScene => ScenePicture != null;

        /// <summary>Numbered pictures («1-сурет», «2-сурет») of the current question.</summary>
        public ObservableCollection<FigureViewModel> Figures { get; } = new ObservableCollection<FigureViewModel>();

        [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowMediaPanel))] private bool _showFigures;

        /// <summary>Media of the user's own, or (when there is none) the verified scene and the verified pictures of the question's signs.</summary>
        public bool ShowMediaPanel => HasMedia || ShowSignPictures || ShowScene || ShowFigures;

        public ObservableCollection<SignPictureViewModel> SignPictures { get; } = new ObservableCollection<SignPictureViewModel>();
        [ObservableProperty] private bool _showNoImageBanner;
        [ObservableProperty] private MediaViewModel? _selectedMedia;
        [ObservableProperty] private string _note = "";
        [ObservableProperty] private bool _noteOpen;
        [ObservableProperty] private bool _isEmpty;
        [ObservableProperty] private bool _canGoPrevious;
        [ObservableProperty] private bool _canGoNext;
        [ObservableProperty] private bool _isLast;
        [ObservableProperty] private bool _needsReviewBadge;
        [ObservableProperty] private bool _modifiedBadge;
        [ObservableProperty] private bool _ownBadge;
        [ObservableProperty] private bool _canEdit;
        [ObservableProperty] private bool _canReport;
        [ObservableProperty] private string _answeredText = "";

        public QuizViewModel(AppState state, MainViewModel main, DialogService dialogs, MediaActions media)
        {
            _state = state;
            _main = main;
            _dialogs = dialogs;
            _media = media;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, __) => OnTick();
            _noteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _noteTimer.Tick += (_, __) => SaveNote();
        }

        public override Section Section => _session?.Mode switch
        {
            QuizMode.Exam => Section.Exam,
            QuizMode.Errors => Section.Errors,
            QuizMode.Favorites => Section.Favorites,
            QuizMode.Search => Section.Search,
            QuizMode.Review => Section.Exam,
            _ => Section.Practice,
        };

        public QuizSession? Session => _session;
        public bool IsExam => _session?.IsExam == true;
        public bool IsReview => _session?.Mode == QuizMode.Review;
        public bool HasTimer => _session?.TimeLimit.HasValue == true;
        public bool HasNavigator => Cells.Count > 0;

        public ObservableCollection<OptionViewModel> Options { get; } = new ObservableCollection<OptionViewModel>();
        public ObservableCollection<NavCellViewModel> Cells { get; } = new ObservableCollection<NavCellViewModel>();
        public ObservableCollection<MediaViewModel> Media { get; } = new ObservableCollection<MediaViewModel>();

        public void Load(QuizSession session)
        {
            _session = session;
            ModeTitle = _state.ModeTitle(session.Mode);
            IsEmpty = session.Items.Count == 0;
            Cells.Clear();
            if (IsExam || IsReview)
                for (int i = 0; i < session.Items.Count; i++) Cells.Add(new NavCellViewModel(i));
            OnPropertyChanged(nameof(IsExam));
            OnPropertyChanged(nameof(IsReview));
            OnPropertyChanged(nameof(HasTimer));
            OnPropertyChanged(nameof(HasNavigator));
            OnPropertyChanged(nameof(Section));
            Refresh();
        }

        public override Task OnNavigatedTo()
        {
            if (_session != null && HasTimer && !_session.IsFinished)
            {
                _session.Resume();
                _timer.Start();
                OnTick();
            }
            return Task.CompletedTask;
        }

        public override void OnNavigatedFrom()
        {
            _timer.Stop();
            SaveNote();
            if (_session == null) return;
            try
            {
                if (_session.IsExam && !_session.IsFinished) _state.Study.SaveExamState(_session);
                if (_session.Mode == QuizMode.Marathon) _state.Study.SaveMarathonPosition(_session);
            }
            catch (Exception ex)
            {
                _state.Log.Error("Could not save session state", ex);
            }
        }

        // ---------- display ----------

        private void Refresh()
        {
            var s = _session;
            var item = s?.Current;
            if (s == null || item == null)
            {
                Options.Clear();
                Media.Clear();
                HasMedia = false;
                SignPictures.Clear();
                ShowSignPictures = false;
                ScenePicture = null;
                ShowNoImageBanner = false;
                ShowFeedback = false;
                return;
            }

            var q = item.Question;
            CounterText = Loc.Format("S.Quiz.Counter", s.CurrentIndex + 1, s.Items.Count);
            AnsweredText = Loc.Format("S.Quiz.Answered", s.AnsweredCount, s.Items.Count);
            Progress = s.Items.Count == 0 ? 0 : 100.0 * (s.CurrentIndex + 1) / s.Items.Count;
            QuestionText = q.Text;
            TopicName = _state.TopicName(q.Topic);
            NeedsReviewBadge = !q.IsOk;
            var kind = _state.EditKindOf(q.Id);
            ModifiedBadge = kind == PddTest.Core.Editing.EditKind.Modified;
            OwnBadge = kind == PddTest.Core.Editing.EditKind.Own;
            // Not during a running exam: the form shows the correct answer.
            CanEdit = !(s.IsExam && !s.IsFinished);
            // Not during a running exam either; never for the user's own questions.
            CanReport = CanEdit && _main.Reporter.CanReport(q);
            CanGoPrevious = s.CanGoPrevious;
            CanGoNext = s.CanGoNext;
            IsLast = !s.CanGoNext;
            IsFlagged = item.Flagged;

            Options.Clear();
            for (int d = 0; d < item.Order.Order.Count; d++)
                Options.Add(new OptionViewModel(d, q.Options[item.Order.Order[d]]));
            UpdateOptionStates();

            try
            {
                IsFavorite = _state.Store.IsFavorite(q.Id);
                _noteTimer.Stop();
                _noteLoading = true;
                Note = _state.Store.GetNote(q.Id);
                _noteLoading = false;
                NoteOpen = Note.Length > 0;
            }
            catch (Exception ex)
            {
                _state.Log.Error("Could not read favourite/note", ex);
            }

            UpdateCells();
            LoadMedia();
        }

        private bool _noteLoading;

        private void UpdateOptionStates()
        {
            var s = _session!;
            var item = s.Current!;
            bool feedback = s.ShowsFeedback && item.IsAnswered || IsReview;
            ShowFeedback = feedback;
            foreach (var o in Options)
            {
                OptionState st = OptionState.Normal;
                bool chosen = item.SelectedDisplay == o.DisplayIndex;
                bool correct = item.Order.CorrectDisplay == o.DisplayIndex;
                if (feedback)
                {
                    if (correct) st = chosen ? OptionState.Correct : OptionState.Missed;
                    else if (chosen) st = OptionState.Wrong;
                }
                else if (chosen)
                {
                    st = OptionState.Selected;
                }
                o.State = st;
                o.AutomationName = o.Number + ". " + o.Text + StateSuffix(st);
            }

            if (feedback)
            {
                IsCorrect = item.IsCorrect == true;
                FeedbackTitle = !item.IsAnswered ? Loc.Get("S.Quiz.NotAnswered") : IsCorrect ? Loc.Get("S.Quiz.Correct") : Loc.Get("S.Quiz.Wrong");
                var q = item.Question;
                Explanation = q.Explanation;
                var shown = string.IsNullOrWhiteSpace(q.RuleRef) ? "" : PddTest.Core.Questions.RuleRefFormat.Display(q.RuleRef);
                RuleRefText = shown.Length == 0 || q.HasExternalSource ? "" : Loc.Format("S.Quiz.RuleRef", shown);
                SourceRefText = shown.Length == 0 || !q.HasExternalSource ? ""
                    : Loc.Format("S.Quiz.SourceRef", q.SourceDoc.Length > 0 ? q.SourceDoc + " (" + shown + ")" : shown);
            }
        }

        private static string StateSuffix(OptionState st) => st switch
        {
            OptionState.Selected => " — " + Loc.Get("S.Option.Selected"),
            OptionState.Correct => " — " + Loc.Get("S.Option.Correct"),
            OptionState.Wrong => " — " + Loc.Get("S.Option.Wrong"),
            OptionState.Missed => " — " + Loc.Get("S.Option.CorrectAnswer"),
            _ => "",
        };

        private void UpdateCells()
        {
            var s = _session;
            if (s == null || Cells.Count != s.Items.Count) return;
            for (int i = 0; i < Cells.Count; i++)
            {
                var it = s.Items[i];
                var c = Cells[i];
                c.IsAnswered = it.IsAnswered;
                c.IsFlagged = it.Flagged;
                c.IsCurrent = i == s.CurrentIndex;
                c.ResultState = s.IsFinished ? (it.IsCorrect == true ? "Correct" : "Wrong") : "None";
                var state = !it.IsAnswered ? Loc.Get("S.Nav.Cell.Unanswered") : Loc.Get("S.Nav.Cell.Answered");
                if (it.Flagged) state += ", " + Loc.Get("S.Nav.Cell.Flagged");
                if (c.IsCurrent) state += ", " + Loc.Get("S.Nav.Cell.Current");
                c.AutomationName = Loc.Format("S.Nav.Cell.Name", c.Number, state);
            }
        }

        private void LoadMedia()
        {
            Media.Clear();
            SignPictures.Clear();
            ShowSignPictures = false;
            ScenePicture = null;
            Figures.Clear();
            ShowFigures = false;
            SelectedMedia = null;
            var q = _session?.Current?.Question;
            if (q == null) return;
            try
            {
                foreach (var e in _state.Media.GetForQuestion(q.Id))
                    Media.Add(new MediaViewModel(e.Item.Id, e.Path, _state.Media.ThumbPathOf(e.Item), e.Item.Kind == PddTest.Core.Storage.MediaKind.Video, e.Link.Caption));
            }
            catch (Exception ex)
            {
                _state.Log.Error("Could not load media for question", ex);
            }
            HasMedia = Media.Count > 0;
            SelectedMedia = Media.FirstOrDefault();
            {
                // The user's own media has priority; otherwise show the verified sign pictures automatically.
                try
                {
                    foreach (var r in _state.SignPicturesFor(q, HasMedia))
                    {
                        var img = _state.SignImages.Get(r);
                        if (img != null) SignPictures.Add(new SignPictureViewModel(r, img));
                    }
                }
                catch (Exception ex)
                {
                    _state.Log.Error("Could not load sign pictures for question", ex);
                }
                ShowSignPictures = SignPictures.Count > 0;
                // The user's own media has priority over the drawn scene too.
                if (!HasMedia)
                {
                    try
                    {
                        var scene = _state.SceneFor(q);
                        if (scene != null) ScenePicture = _state.SignImages.GetSvg(scene.Svg);
                    }
                    catch (Exception ex)
                    {
                        _state.Log.Error("Could not load the scene for question", ex);
                    }
                    try
                    {
                        var figures = new System.Collections.Generic.List<FigureViewModel>();
                        foreach (var (f, scene, sign) in _state.FiguresFor(q))
                        {
                            var img = scene != null ? _state.SignImages.GetSvg(scene.Svg) : _state.SignImages.Get(sign);
                            if (img == null) break;
                            figures.Add(new FigureViewModel(f.Label, img, sign != null));
                        }
                        // All or nothing: the options name the pictures by number.
                        if (figures.Count == q.Figures.Count)
                            foreach (var fv in figures) Figures.Add(fv);
                    }
                    catch (Exception ex)
                    {
                        _state.Log.Error("Could not load the figures for question", ex);
                    }
                    ShowFigures = Figures.Count > 0;
                }
            }
            ShowNoImageBanner = q.NeedsImage && !HasMedia && !ShowSignPictures && !ShowScene && !ShowFigures;
        }

        // ---------- answering and navigation ----------

        [RelayCommand]
        private void Select(OptionViewModel? option)
        {
            if (option != null) SelectIndex(option.DisplayIndex);
        }

        public void SelectIndex(int displayIndex)
        {
            var s = _session;
            if (s == null || s.Current == null) return;
            if (IsExam && s.IsTimeUp)
            {
                _ = TimeUp();
                return;
            }
            var outcome = s.Answer(displayIndex);
            if (outcome == null) return;
            try
            {
                _state.Study.OnAnswered(s, outcome);
            }
            catch (Exception ex)
            {
                _state.Log.Error("Could not save answer", ex);
                _dialogs.Error(Loc.Get("S.Error.SaveAnswer"), ex);
            }
            UpdateOptionStates();
            UpdateCells();
            AnsweredText = Loc.Format("S.Quiz.Answered", s.AnsweredCount, s.Items.Count);
        }

        [RelayCommand]
        private void Next()
        {
            if (_session?.Next() == true) AfterMove();
        }

        [RelayCommand]
        private void Previous()
        {
            if (_session?.Previous() == true) AfterMove();
        }

        [RelayCommand]
        private void GoTo(NavCellViewModel? cell)
        {
            if (cell != null && _session?.GoTo(cell.Index) == true) AfterMove();
        }

        /// <summary>Jumps to a question (screenshots, search results).</summary>
        public void JumpTo(int index)
        {
            if (_session != null && _session.GoTo(index)) AfterMove();
        }

        private void AfterMove()
        {
            SaveNote();
            Refresh();
            if (_session?.Mode == QuizMode.Marathon)
            {
                try { _state.Study.SaveMarathonPosition(_session); }
                catch (Exception ex) { _state.Log.Error("Could not save marathon position", ex); }
            }
        }

        [RelayCommand]
        private void ToggleFlag()
        {
            if (_session == null || _session.IsFinished) return;
            _session.ToggleFlag();
            IsFlagged = _session.Current?.Flagged == true;
            UpdateCells();
            if (IsExam) _state.Study.SaveExamState(_session);
        }

        [RelayCommand]
        private void ToggleFavorite()
        {
            var q = _session?.Current?.Question;
            if (q == null) return;
            IsFavorite = !IsFavorite;
            _state.Store.SetFavorite(q.Id, IsFavorite);
            _main.ShowToast(Loc.Get(IsFavorite ? "S.Fav.Added" : "S.Fav.Removed"));
        }

        [RelayCommand]
        private void ToggleNote() => NoteOpen = !NoteOpen;

        partial void OnNoteChanged(string value)
        {
            if (_noteLoading) return;
            _noteTimer.Stop();
            _noteTimer.Start();
        }

        private void SaveNote()
        {
            _noteTimer.Stop();
            var q = _session?.Current?.Question;
            if (q == null || _noteLoading) return;
            try { _state.Store.SetNote(q.Id, Note); }
            catch (Exception ex) { _state.Log.Error("Could not save note", ex); }
        }

        [RelayCommand]
        private async Task Finish()
        {
            var s = _session;
            if (s == null || _finishing) return;
            if (IsReview)
            {
                await _main.GoBack();
                return;
            }

            if (s.IsExam)
            {
                int left = s.Items.Count - s.AnsweredCount;
                var msg = left > 0 ? Loc.Format("S.Exam.FinishConfirmUnanswered", left) : Loc.Get("S.Exam.FinishConfirm");
                if (!_dialogs.Confirm(Loc.Get("S.Exam.FinishTitle"), msg, Loc.Get("S.Common.Finish"))) return;
            }
            await FinishNow();
        }

        private async Task FinishNow()
        {
            var s = _session!;
            _finishing = true;
            _timer.Stop();
            SaveNote();
            QuizResult result;
            try
            {
                if (s.IsExam)
                {
                    result = await Task.Run(() => _state.Study.FinishExam(s));
                }
                else
                {
                    if (s.Mode == QuizMode.Marathon) _state.Study.SaveMarathonPosition(s);
                    s.Finish();
                    result = s.GetResult(_state.Settings.PassPercent);
                }
            }
            catch (Exception ex)
            {
                _state.Log.Error("Could not finish session", ex);
                _dialogs.Error(Loc.Get("S.Error.SaveAnswer"), ex);
                _finishing = false;
                return;
            }
            await _main.Navigate<ResultViewModel>(r => r.Load(s, result));
        }

        private async Task TimeUp()
        {
            if (_finishing || _session == null) return;
            _timer.Stop();
            _dialogs.Info(Loc.Get("S.Exam.TimeUpTitle"), Loc.Get("S.Exam.TimeUpText"));
            await FinishNow();
        }

        [RelayCommand]
        private Task Close() => _main.GoBack();

        [RelayCommand]
        private void ReportError()
        {
            var q = _session?.Current?.Question;
            if (q != null && CanReport) _main.Reporter.Report(q, t => _main.ShowToast(t));
        }

        /// <summary>The question's rule_ref in «ПДД мәтіні»; «Артқа» returns to this question.</summary>
        [RelayCommand]
        private Task OpenRule()
        {
            var q = _session?.Current?.Question;
            if (q == null || string.IsNullOrWhiteSpace(q.RuleRef) || q.HasExternalSource) return Task.CompletedTask;
            return _main.OpenRules(q.RuleRef, this);
        }

        /// <summary>"Өңдеу": opens the question in the editor; the change applies from the next session.</summary>

        [RelayCommand]
        private Task EditQuestion()
        {
            var q = _session?.Current?.Question;
            if (q == null || !CanEdit) return Task.CompletedTask;
            var before = _state.Merged;
            var current = before.All.Find(q.Id) ?? q;
            return _main.Navigate<QuestionEditorViewModel>(e => e.Init(current, null, async () =>
            {
                await _main.Show(this);
                if (!ReferenceEquals(before, _state.Merged)) _main.ShowToast(Loc.Get("S.Editor.FromQuiz"));
            }));
        }

        private void OnTick()
        {
            var s = _session;
            if (s == null || !s.TimeLimit.HasValue) return;
            var rem = s.Remaining ?? TimeSpan.Zero;
            TimerText = Loc.Duration(rem);
            TimerAutomationName = Loc.Format("S.Quiz.TimeLeft", TimerText);
            TimerWarning = rem.TotalMinutes < 5;
            if (s.IsTimeUp && !s.IsFinished)
            {
                _ = TimeUp();
                return;
            }
            // Persist elapsed time now and then so a crash loses little.
            if (++_ticks % 15 == 0 && s.IsExam) _state.Study.SaveExamState(s);
        }

        // ---------- media ----------

        [RelayCommand]
        private async Task AddMedia()
        {
            var q = _session?.Current?.Question;
            if (q == null) return;
            var files = _dialogs.OpenFiles(MediaActions.FileFilter, true);
            if (files.Length == 0) return;
            await AddFiles(files);
        }

        private async Task AddFiles(string[] files)
        {
            var q = _session?.Current?.Question;
            if (q == null) return;
            IsBusy = true;
            try
            {
                int n = await _media.ImportAndLink(files, q.Id);
                if (n > 0) _main.ShowToast(Loc.Format("S.Media.Added", n));
            }
            finally
            {
                IsBusy = false;
            }
            LoadMedia();
        }

        public override async Task<bool> HandleDrop(string[] files)
        {
            if (_session?.Current == null) return false;
            await AddFiles(files);
            return true;
        }

        [RelayCommand]
        private void SelectMedia(MediaViewModel? m)
        {
            if (m != null) SelectedMedia = m;
        }

        [RelayCommand]
        private void OpenMedia(MediaViewModel? m)
        {
            m ??= SelectedMedia;
            if (m != null && m.IsImage) _main.OpenImage(m.Path);
        }

        [RelayCommand]
        private void RemoveMedia(MediaViewModel? m)
        {
            m ??= SelectedMedia;
            var q = _session?.Current?.Question;
            if (m == null || q == null) return;
            if (!_dialogs.Confirm(Loc.Get("S.Media.UnlinkTitle"), Loc.Get("S.Media.UnlinkText"), Loc.Get("S.Media.Unlink"), danger: true)) return;
            _state.Media.Unlink(q.Id, m.MediaId);
            LoadMedia();
        }

        [RelayCommand]
        private void MoveMediaLeft(MediaViewModel? m) => MoveMedia(m ?? SelectedMedia, -1);

        [RelayCommand]
        private void MoveMediaRight(MediaViewModel? m) => MoveMedia(m ?? SelectedMedia, +1);

        /// <summary>Reorder (buttons or drag and drop in the thumbnail strip).</summary>
        public void MoveMedia(MediaViewModel? m, int delta)
        {
            var q = _session?.Current?.Question;
            if (m == null || q == null) return;
            int i = Media.IndexOf(m), j = i + delta;
            if (i < 0 || j < 0 || j >= Media.Count) return;
            Media.Move(i, j);
            _state.Media.Reorder(q.Id, Media.Select(x => x.MediaId).ToList());
            SelectedMedia = m;
        }

        public void MoveMediaTo(MediaViewModel m, int newIndex)
        {
            int i = Media.IndexOf(m);
            if (i < 0 || newIndex < 0 || newIndex >= Media.Count || i == newIndex) return;
            MoveMedia(m, newIndex - i);
        }

        [RelayCommand]
        private void SaveCaption(MediaViewModel? m)
        {
            m ??= SelectedMedia;
            var q = _session?.Current?.Question;
            if (m == null || q == null) return;
            _state.Media.SetCaption(q.Id, m.MediaId, (m.Caption ?? "").Trim());
        }

        /// <summary>The video player reports the duration once it knows it.</summary>
        public void OnVideoDuration(long mediaId, long ms)
        {
            try { _state.Store.UpdateMediaInfo(mediaId, ms, null, null); }
            catch (Exception ex) { _state.Log.Error("Could not store video duration", ex); }
        }

        // ---------- keyboard ----------

        public override bool HandleKey(Key key, ModifierKeys mods)
        {
            if (_session == null || IsEmpty || mods != ModifierKeys.None) return false;
            int digit = key >= Key.D1 && key <= Key.D6 ? key - Key.D1 : key >= Key.NumPad1 && key <= Key.NumPad6 ? key - Key.NumPad1 : -1;
            if (digit >= 0)
            {
                if (digit < Options.Count) SelectIndex(digit);
                return true;
            }
            switch (key)
            {
                case Key.Enter:
                case Key.Right:
                    if (CanGoNext) Next();
                    else if (key == Key.Enter && ShowFeedback && !IsExam) _ = Finish();
                    return true;
                case Key.Left:
                    Previous();
                    return true;
                case Key.F:
                    if (!IsReview) ToggleFlag();
                    return true;
                case Key.S:
                    ToggleFavorite();
                    return true;
            }
            return false;
        }
    }
}
