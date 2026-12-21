using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Editing;
using PddTest.Core.Questions;

namespace PddTest.App.ViewModels
{
    /// <summary>One answer option in the form.</summary>
    public sealed partial class OptionEditRow : ObservableObject
    {
        private readonly QuestionEditorViewModel _owner;

        [ObservableProperty] private string _text = "";
        [ObservableProperty] private bool _isCorrect;
        [ObservableProperty] private int _number;
        [ObservableProperty] private bool _isPinned;
        [ObservableProperty] private bool _hasError;
        [ObservableProperty] private bool _canMoveUp;
        [ObservableProperty] private bool _canMoveDown;

        public OptionEditRow(QuestionEditorViewModel owner, string text, bool correct)
        {
            _owner = owner;
            _text = text;
            _isCorrect = correct;
        }

        public string Name => Loc.Format("S.Editor.Option.Name", Number);
        public string CorrectName => Loc.Format("S.Editor.Option.Correct", Number);

        partial void OnNumberChanged(int value)
        {
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(CorrectName));
        }

        partial void OnTextChanged(string value) => _owner.OnFormChanged();

        partial void OnIsCorrectChanged(bool value)
        {
            if (value) _owner.SetCorrect(this);
            _owner.OnFormChanged();
        }
    }

    public sealed class IssueRow
    {
        public IssueRow(ValidationIssue issue)
        {
            Issue = issue;
            Text = EditorText.Issue(issue);
            Severity = Loc.Get(issue.IsError ? "S.Editor.Severity.Error" : "S.Editor.Severity.Warning");
        }

        public ValidationIssue Issue { get; }
        public string Text { get; }
        public string Severity { get; }
        public bool IsError => Issue.IsError;
        public bool HasSimilar => Issue.Code == IssueCode.SimilarQuestion;
        public string AutomationName => Severity + ": " + Text;
    }

    public sealed class PreviewOption
    {
        public PreviewOption(int number, string text, bool correct, bool pinned)
        {
            Number = number;
            Text = text;
            IsCorrect = correct;
            IsPinned = pinned;
        }

        public int Number { get; }
        public string Text { get; }
        public bool IsCorrect { get; }
        public bool IsPinned { get; }
    }

    public sealed class DifficultyChoice
    {
        public DifficultyChoice(int value) { Value = value; Name = Loc.Get("S.Editor.Difficulty." + value.ToString(CultureInfo.InvariantCulture)); }
        public int Value { get; }
        public string Name { get; }
        public override string ToString() => Name;
    }

    /// <summary>
    /// The edit form: topic, text, 3–6 options with one correct answer, explanation, rule_ref, difficulty, sign codes,
    /// needs_image; live preview as in the quiz; checks from validate.py; undo/redo (Ctrl+Z, Ctrl+Y) inside the form.
    /// </summary>
    public sealed partial class QuestionEditorViewModel : PageViewModel
    {
        private const int UndoLimit = 100;

        private readonly AppState _state;
        private readonly MainViewModel _main;
        private readonly DialogService _dialogs;
        private readonly DispatcherTimer _checkTimer;
        private readonly List<QuestionDraft> _undo = new List<QuestionDraft>();
        private readonly List<QuestionDraft> _redo = new List<QuestionDraft>();
        private QuestionDraft _committed = new QuestionDraft(); // state before the current burst of typing
        private QuestionDraft _saved = new QuestionDraft();      // state when opened or last saved
        private Question? _source;                                 // source-base version (null for own questions)
        private Func<Task>? _back;
        private bool _applying;
        private bool _burst;
        private int _seed = 1;

        [ObservableProperty] private string _id = "";
        [ObservableProperty] private TopicFilter? _topic;
        [ObservableProperty] private string _text = "";
        [ObservableProperty] private string _explanation = "";
        [ObservableProperty] private string _ruleRef = "";
        [ObservableProperty] private DifficultyChoice? _difficulty;
        [ObservableProperty] private string _signs = "";
        [ObservableProperty] private bool _needsImage;

        /// <summary>"figures", one per line: "1 scene obshchie-101-1", "2 sign 2.4".</summary>
        [ObservableProperty] private string _figures = "";

        /// <summary>Inverse of "shuffle_options": options name the pictures, keep their order.</summary>
        [ObservableProperty] private bool _fixedOrder;
        [ObservableProperty] private bool _shufflePreview = true;

        [ObservableProperty] private string _title = "";
        [ObservableProperty] private string _idText = "";
        [ObservableProperty] private EditKind _kind;
        [ObservableProperty] private bool _isHidden;
        [ObservableProperty] private bool _hasConflict;
        [ObservableProperty] private bool _hasErrors;
        [ObservableProperty] private bool _isDirty;
        [ObservableProperty] private bool _canUndo;
        [ObservableProperty] private bool _canRedo;
        [ObservableProperty] private IReadOnlyList<IssueRow> _issues = Array.Empty<IssueRow>();
        [ObservableProperty] private IReadOnlyList<PreviewOption> _previewOptions = Array.Empty<PreviewOption>();
        [ObservableProperty] private string _previewText = "";
        [ObservableProperty] private string _previewTopic = "";

        public QuestionEditorViewModel(AppState state, MainViewModel main, DialogService dialogs)
        {
            _state = state;
            _main = main;
            _dialogs = dialogs;
            _checkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _checkTimer.Tick += (_, __) => { _checkTimer.Stop(); EndBurst(); Check(); };
            Options.CollectionChanged += (_, __) => Renumber();
            Topics = state.SourceBank.Topics.Concat(state.Bank.Topics).Distinct(StringComparer.Ordinal)
                .Select(t => new TopicFilter(t, state.TopicShortName(t))).ToList();
            Difficulties = new[] { 1, 2, 3 }.Select(i => new DifficultyChoice(i)).ToList();
        }

        public override Section Section => Section.Editor;

        public ObservableCollection<OptionEditRow> Options { get; } = new ObservableCollection<OptionEditRow>();
        public List<TopicFilter> Topics { get; }
        public List<DifficultyChoice> Difficulties { get; }

        public bool IsOwn => Kind == EditKind.Own;
        public bool IsModified => Kind == EditKind.Modified;
        public bool IsNew => _source == null && !_state.Merged.Edits.ContainsKey(Id);
        public bool CanHide => !IsNew;
        public bool CanDelete => IsOwn && !IsNew;
        public bool CanRevert => IsModified;
        public bool CanCopy => !IsNew;
        /// <summary>Only for questions of the base: own and new questions are not in the repository.</summary>
        public bool CanReport => !IsNew && !IsOwn && _source != null && _main.Reporter.CanReport(_source);
        public bool CanAddOption => Options.Count < QuestionLoader.MaxOptions;
        public bool CanSave => !HasErrors && (IsDirty || IsNew);
        public string HideText => Loc.Get(IsHidden ? "S.Editor.Show" : "S.Editor.Hide");

        /// <param name="question">The question as shown now (merged); null for a new question.</param>
        /// <param name="copyFrom">Start a new own question from a copy of this one.</param>
        /// <param name="back">Where "Бас тарту" and "Сақтау" return to.</param>
        public void Init(Question? question, Question? copyFrom, Func<Task> back)
        {
            _back = back;
            QuestionDraft draft;
            if (question != null)
            {
                draft = QuestionDraft.From(question);
                _source = _state.SourceBank.Find(question.Id);
            }
            else if (copyFrom != null)
            {
                draft = QuestionDraft.From(copyFrom);
                draft.Id = "";
                draft.Status = "ok";
                _source = null;
            }
            else
            {
                draft = new QuestionDraft
                {
                    Topic = _state.SourceBank.Topics.FirstOrDefault() ?? "",
                    Options = new List<string> { "", "", "" },
                    Correct = -1,
                    PddEdition = _state.SourceBank.PddEdition,
                };
                _source = null;
            }
            _saved = draft.Clone();
            Apply(draft);
            _committed = draft.Clone();
            _undo.Clear();
            _redo.Clear();
            UpdateHeader();
            Check();
        }

        public override Task OnNavigatedTo()
        {
            Check();
            return Task.CompletedTask;
        }

        // ---------- form <-> draft ----------

        public QuestionDraft ToDraft()
        {
            var d = _saved.Clone();
            d.Id = Id;
            d.Topic = Topic?.Key ?? "";
            d.Text = Text ?? "";
            d.Options = Options.Select(o => o.Text ?? "").ToList();
            d.Correct = Options.ToList().FindIndex(o => o.IsCorrect);
            d.Explanation = Explanation ?? "";
            d.RuleRef = RuleRef ?? "";
            d.Difficulty = Difficulty?.Value ?? 2;
            d.SignCodes = (Signs ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            d.NeedsImage = NeedsImage;
            d.Figures = QuestionFigure.ParseLines(Figures);
            d.ShuffleOptions = !FixedOrder;
            return d;
        }

        private void Apply(QuestionDraft d)
        {
            _applying = true;
            try
            {
                Id = d.Id;
                Topic = Topics.FirstOrDefault(t => t.Key == d.Topic);
                if (Topic == null && !string.IsNullOrEmpty(d.Topic))
                {
                    Topics.Add(new TopicFilter(d.Topic, _state.TopicShortName(d.Topic)));
                    Topic = Topics[Topics.Count - 1];
                }
                Text = d.Text;
                Options.Clear();
                for (int i = 0; i < d.Options.Count; i++) Options.Add(new OptionEditRow(this, d.Options[i], i == d.Correct));
                Explanation = d.Explanation;
                RuleRef = d.RuleRef;
                Difficulty = Difficulties.FirstOrDefault(x => x.Value == d.Difficulty) ?? Difficulties[1];
                Signs = string.Join(", ", d.SignCodes);
                NeedsImage = d.NeedsImage;
                Figures = QuestionFigure.FormatLines(d.Figures);
                FixedOrder = !d.ShuffleOptions;
            }
            finally
            {
                _applying = false;
            }
            Renumber();
        }

        partial void OnTopicChanged(TopicFilter? value) => OnFormChanged();
        partial void OnTextChanged(string value) => OnFormChanged();
        partial void OnExplanationChanged(string value) => OnFormChanged();
        partial void OnRuleRefChanged(string value) => OnFormChanged();
        partial void OnDifficultyChanged(DifficultyChoice? value) => OnFormChanged();
        partial void OnSignsChanged(string value) => OnFormChanged();
        partial void OnNeedsImageChanged(bool value) => OnFormChanged();
        partial void OnFiguresChanged(string value) => OnFormChanged();
        partial void OnFixedOrderChanged(bool value) => OnFormChanged();
        partial void OnShufflePreviewChanged(bool value) => UpdatePreview(ToDraft());
        partial void OnHasErrorsChanged(bool value) => OnPropertyChanged(nameof(CanSave));
        partial void OnIsDirtyChanged(bool value) => OnPropertyChanged(nameof(CanSave));

        /// <summary>Any field changed: remember the state before this burst of typing for undo, check again shortly.</summary>
        public void OnFormChanged()
        {
            if (_applying) return;
            if (!_burst)
            {
                _burst = true;
                Push(_undo, _committed);
                _redo.Clear();
                UpdateUndoState();
            }
            _checkTimer.Stop();
            _checkTimer.Start();
            IsDirty = !SameAsSaved(ToDraft());
        }

        private void EndBurst()
        {
            _burst = false;
            _committed = ToDraft();
        }

        private bool SameAsSaved(QuestionDraft d) => d.SameContent(_saved) && d.Id == _saved.Id;

        private static void Push(List<QuestionDraft> stack, QuestionDraft d)
        {
            stack.Add(d.Clone());
            if (stack.Count > UndoLimit) stack.RemoveAt(0);
        }

        private void UpdateUndoState()
        {
            CanUndo = _undo.Count > 0;
            CanRedo = _redo.Count > 0;
        }

        [RelayCommand]
        public void Undo()
        {
            _checkTimer.Stop();
            if (_burst) EndBurst();
            if (_undo.Count == 0) return;
            var current = ToDraft();
            var prev = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            Push(_redo, current);
            Apply(prev);
            _committed = prev.Clone();
            UpdateUndoState();
            IsDirty = !SameAsSaved(prev);
            Check();
        }

        [RelayCommand]
        public void Redo()
        {
            _checkTimer.Stop();
            if (_burst) EndBurst();
            if (_redo.Count == 0) return;
            var current = ToDraft();
            var next = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            Push(_undo, current);
            Apply(next);
            _committed = next.Clone();
            UpdateUndoState();
            IsDirty = !SameAsSaved(next);
            Check();
        }

        // ---------- options ----------

        public void SetCorrect(OptionEditRow row)
        {
            foreach (var o in Options)
                if (!ReferenceEquals(o, row) && o.IsCorrect) o.IsCorrect = false;
        }

        private void Renumber()
        {
            for (int i = 0; i < Options.Count; i++)
            {
                var o = Options[i];
                o.Number = i + 1;
                o.CanMoveUp = i > 0;
                o.CanMoveDown = i < Options.Count - 1;
                o.IsPinned = _state.Shuffler.IsPinned(o.Text ?? "");
            }
            OnPropertyChanged(nameof(CanAddOption));
        }

        [RelayCommand]
        private void AddOption()
        {
            if (Options.Count >= QuestionLoader.MaxOptions) return;
            // A new option goes before the pinned ones ("барлығы дұрыс" stays last).
            int at = Options.Count;
            while (at > 0 && _state.Shuffler.IsPinned(Options[at - 1].Text ?? "")) at--;
            BeforeStructuralChange();
            Options.Insert(at, new OptionEditRow(this, "", false));
            OnFormChanged();
        }

        [RelayCommand]
        private void RemoveOption(OptionEditRow? row)
        {
            if (row == null) return;
            BeforeStructuralChange();
            Options.Remove(row);
            OnFormChanged();
        }

        [RelayCommand]
        private void MoveUp(OptionEditRow? row) => Move(row, -1);

        [RelayCommand]
        private void MoveDown(OptionEditRow? row) => Move(row, +1);

        private void Move(OptionEditRow? row, int delta)
        {
            if (row == null) return;
            int i = Options.IndexOf(row);
            MoveOption(i, i + delta);
        }

        /// <summary>Reorders options (arrow buttons and drag and drop).</summary>
        public void MoveOption(int from, int to)
        {
            if (from < 0 || from >= Options.Count || to < 0 || to >= Options.Count || from == to) return;
            BeforeStructuralChange();
            Options.Move(from, to);
            Renumber();
            OnFormChanged();
        }

        /// <summary>Adding, removing and moving options are separate undo steps.</summary>
        private void BeforeStructuralChange()
        {
            if (_burst) EndBurst();
            _checkTimer.Stop();
        }

        // ---------- checks and preview ----------

        private void Check()
        {
            var d = ToDraft();
            foreach (var o in Options) o.IsPinned = _state.Shuffler.IsPinned(o.Text ?? "");
            var others = _state.Merged.All.Questions;
            var issues = _state.Validator.Validate(d, _source, others);
            Issues = issues.OrderBy(i => i.IsError ? 0 : 1).Select(i => new IssueRow(i)).ToList();
            HasErrors = issues.Any(i => i.IsError);
            var bad = new HashSet<int>(issues.Where(i => i.Option >= 0 && i.IsError).Select(i => i.Option));
            for (int i = 0; i < Options.Count; i++) Options[i].HasError = bad.Contains(i);
            IsDirty = !SameAsSaved(d);
            UpdatePreview(d);
        }

        private void UpdatePreview(QuestionDraft d)
        {
            PreviewText = string.IsNullOrWhiteSpace(d.Text) ? Loc.Get("S.Editor.PreviewEmpty") : d.Text.Trim();
            PreviewTopic = string.IsNullOrEmpty(d.Topic) ? "" : _state.TopicName(d.Topic);
            var opts = d.Options.Select(o => (o ?? "").Trim()).ToList();
            if (opts.Count == 0)
            {
                PreviewOptions = Array.Empty<PreviewOption>();
                return;
            }
            // The quiz's own shuffler: pinned options ("барлығы дұрыс" …) stay last.
            var q = new Question("preview", d.Topic, d.QType, d.Text, opts, Math.Max(0, Math.Min(opts.Count - 1, d.Correct)), "", "", 1,
                Array.Empty<string>(), false, new[] { "all" }, "ok", false, "");
            var order = _state.Shuffler.Shuffle(q, new Random(_seed), ShufflePreview);
            PreviewOptions = order.Order.Select((orig, i) => new PreviewOption(i + 1, opts[orig], orig == d.Correct, _state.Shuffler.IsPinned(opts[orig]))).ToList();
        }

        [RelayCommand]
        private void Reshuffle()
        {
            _seed++;
            UpdatePreview(ToDraft());
        }

        private void UpdateHeader()
        {
            var m = _state.Merged;
            Kind = m.KindOf(Id);
            if (Kind == EditKind.None && !string.IsNullOrEmpty(Id) && m.Edits.TryGetValue(Id, out var e)) Kind = e.Kind;
            IsHidden = !string.IsNullOrEmpty(Id) && m.IsHidden(Id);
            HasConflict = !string.IsNullOrEmpty(Id) && m.HasConflict(Id);
            Title = Loc.Get(IsNew ? "S.Editor.Form.New" : "S.Editor.Form.Edit");
            IdText = string.IsNullOrEmpty(Id) ? Loc.Get("S.Editor.Form.NewId") : Loc.Format("S.Editor.Form.Id", Id);
            foreach (var p in new[] { nameof(IsOwn), nameof(IsModified), nameof(IsNew), nameof(CanHide), nameof(CanDelete), nameof(CanReport), nameof(CanRevert),
                nameof(CanCopy), nameof(CanSave), nameof(HideText) })
                OnPropertyChanged(p);
        }

        // ---------- actions ----------

        [RelayCommand]
        private async Task Save()
        {
            _checkTimer.Stop();
            if (_burst) EndBurst();
            Check();
            if (HasErrors)
            {
                _dialogs.Warning(Loc.Get("S.Editor.Title"), Loc.Get("S.Editor.HasErrors"));
                return;
            }
            var d = ToDraft();
            try
            {
                var kind = _state.Edits.Save(d, _state.Merged);
                _state.RefreshEdits();
                Id = d.Id;
                _saved = d.Clone();
                _committed = d.Clone();
                IsDirty = false;
                UpdateHeader();
                _main.ShowToast(kind == EditKind.Own ? Loc.Format("S.Editor.SavedOwn", d.Id) : kind == EditKind.None ? Loc.Get("S.Editor.SavedSame") : Loc.Get("S.Editor.Saved"));
                await GoBack();
            }
            catch (Exception ex)
            {
                _state.Log.Error("Question edit could not be saved", ex);
                _dialogs.Error(Loc.Get("S.Editor.SaveError"), ex);
            }
        }

        [RelayCommand]
        private async Task Cancel()
        {
            if (IsDirty && !_dialogs.Confirm(Loc.Get("S.Editor.DiscardTitle"), Loc.Get("S.Editor.DiscardText"), Loc.Get("S.Editor.Discard"))) return;
            IsDirty = false;
            await GoBack();
        }

        private Task GoBack() => _back != null ? _back() : _main.NavigateSection(Section.Editor);

        [RelayCommand]
        private void ToggleHidden()
        {
            if (IsNew) return;
            bool hide = !IsHidden;
            _state.Edits.SetHidden(Id, hide);
            _state.RefreshEdits();
            UpdateHeader();
            _main.ShowToast(Loc.Get(hide ? "S.Editor.HiddenToast" : "S.Editor.ShownToast"));
        }

        [RelayCommand]
        private async Task Revert()
        {
            if (!IsModified || _source == null) return;
            if (!_dialogs.Confirm(Loc.Get("S.Editor.RevertTitle"), Loc.Get("S.Editor.RevertText"), Loc.Get("S.Editor.Revert"))) return;
            _state.Edits.Revert(Id);
            _state.RefreshEdits();
            Init(_state.Merged.All.Find(Id) ?? _source, null, _back ?? (() => _main.NavigateSection(Section.Editor)));
            _main.ShowToast(Loc.Get("S.Editor.Reverted"));
            await Task.CompletedTask;
        }

        [RelayCommand]
        private async Task Delete()
        {
            if (!CanDelete) return;
            if (!_dialogs.Confirm(Loc.Get("S.Editor.DeleteTitle"), Loc.Get("S.Editor.DeleteText"), Loc.Get("S.Editor.Delete"), danger: true)) return;
            _state.Edits.Delete(Id, _state.Merged);
            _state.RefreshEdits();
            IsDirty = false;
            _main.ShowToast(Loc.Get("S.Editor.Deleted"));
            await GoBack();
        }

        [RelayCommand]
        private void CopyFrom()
        {
            if (IsNew) return;
            if (IsDirty && !_dialogs.Confirm(Loc.Get("S.Editor.DiscardTitle"), Loc.Get("S.Editor.DiscardText"), Loc.Get("S.Editor.Discard"))) return;
            var copy = ToDraft().ToQuestion();
            Init(null, copy, _back ?? (() => _main.NavigateSection(Section.Editor)));
        }

        [RelayCommand]
        private void History()
        {
            if (string.IsNullOrEmpty(Id)) return;
            var vm = new HistoryViewModel(_state.Edits.History(Id));
            if (_dialogs.ShowWide(Loc.Get("S.Editor.HistoryTitle"), Loc.Format("S.Editor.HistoryText", PddTest.Core.Storage.ProgressStore.HistoryLimit), vm,
                    Loc.Get("S.Editor.HistoryRestore"), Loc.Get("S.Common.Close"))
                && vm.Selected?.Draft != null)
            {
                var d = vm.Selected.Draft.Clone();
                d.Id = Id;
                if (_burst) EndBurst();
                Push(_undo, ToDraft());
                _redo.Clear();
                Apply(d);
                _committed = d.Clone();
                UpdateUndoState();
                Check();
            }
        }

        /// <summary>«Тармақты ашу»: the same «ПДД мәтіні» screen, in a dialog so that unsaved edits stay as they are.</summary>
        [RelayCommand]
        private async Task OpenPoint()
        {
            var r = (RuleRef ?? "").Trim();
            if (r.Length == 0)
            {
                _dialogs.Info(Loc.Get("S.Editor.OpenPoint"), Loc.Get("S.Editor.PointEmpty"));
                return;
            }
            if (PddTest.Core.Questions.RuleRefFormat.IsExternal(r))
            {
                _dialogs.Info(Loc.Get("S.Editor.OpenPoint"), Loc.Format("S.Editor.PointExternal", PddTest.Core.Questions.RuleRefFormat.Display(r)));
                return;
            }
            var reader = new PddTextViewModel(_state, _main) { Embedded = true, ShowToc = false };
            reader.OpenRef(r);
            await reader.OnNavigatedTo();
            _dialogs.ShowWide(Loc.Format("S.Editor.PointTitle", r), "", reader, Loc.Get("S.Common.Close"));
            reader.OnNavigatedFrom();
        }

        [RelayCommand]
        private void ReportError()
        {
            if (CanReport) _main.Reporter.Report(_source, t => _main.ShowToast(t));
        }

        [RelayCommand]
        private void OpenSimilar(IssueRow? row)
        {
            var q = row == null ? null : _state.Merged.All.Find(row.Issue.Arg);
            if (q == null) return;
            _dialogs.ShowWide(Loc.Format("S.Editor.SimilarTitle", q.Id), "", new ConflictSide(Loc.Get("S.Editor.SimilarOpen"), QuestionDraft.From(q), _state), Loc.Get("S.Common.Close"));
        }

        public override bool HandleKey(Key key, ModifierKeys modifiers)
        {
            if (modifiers == ModifierKeys.Control && key == Key.S) { _ = Save(); return true; }
            return false;
        }

        /// <summary>Called by the view for Ctrl+Z / Ctrl+Y / Ctrl+S even inside text boxes.</summary>
        public bool HandleFormKey(Key key, ModifierKeys modifiers)
        {
            if (modifiers == ModifierKeys.Control && key == Key.Z) { Undo(); return true; }
            if ((modifiers == ModifierKeys.Control && key == Key.Y) || (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.Z)) { Redo(); return true; }
            if (modifiers == ModifierKeys.Control && key == Key.S) { _ = Save(); return true; }
            return false;
        }

        /// <summary>For screenshots: put the form into a given state without the undo history.</summary>
        public void SetDraftForDemo(QuestionDraft d)
        {
            Apply(d);
            _committed = d.Clone();
            Check();
        }
    }

    public sealed class HistoryRow
    {
        public HistoryRow(HistoryEntry e)
        {
            Entry = e;
            Line = Loc.Format("S.Editor.HistoryLine", Loc.Date(e.SavedUtc.ToLocalTime()), EditorText.HistoryAction(e.Action));
            Preview = e.Draft == null ? "" : e.Draft.Text;
        }

        public HistoryEntry Entry { get; }
        public QuestionDraft? Draft => Entry.Draft;
        public string Line { get; }
        public string Preview { get; }
        public bool HasDraft => Entry.Draft != null;
    }

    public sealed partial class HistoryViewModel : ObservableObject
    {
        [ObservableProperty] private HistoryRow? _selected;

        public HistoryViewModel(IReadOnlyList<HistoryEntry> entries)
        {
            Rows = entries.Select(e => new HistoryRow(e)).ToList();
            _selected = Rows.FirstOrDefault(r => r.HasDraft);
        }

        public IReadOnlyList<HistoryRow> Rows { get; }
        public bool IsEmpty => Rows.Count == 0;
    }
}
