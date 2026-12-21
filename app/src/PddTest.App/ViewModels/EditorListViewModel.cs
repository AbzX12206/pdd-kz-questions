using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Editing;
using PddTest.Core.Questions;

namespace PddTest.App.ViewModels
{
    /// <summary>One question in the editor list.</summary>
    public sealed class EditorRow
    {
        public EditorRow(Question q, string topicName, EditKind kind, bool hidden, bool conflict, bool noImage)
        {
            Question = q;
            TopicName = topicName;
            Kind = kind;
            IsHidden = hidden;
            HasConflict = conflict;
            NoImage = noImage;
        }

        public Question Question { get; }
        public string Id => Question.Id;
        public string Text => Question.Text;
        public string TopicName { get; }
        public string RuleRef => RuleRefFormat.Display(Question.RuleRef);
        public EditKind Kind { get; }
        public bool IsModified => Kind == EditKind.Modified;
        public bool IsOwn => Kind == EditKind.Own;
        public bool IsHidden { get; }
        public bool HasConflict { get; }
        public bool NoImage { get; }
        public bool NeedsReview => !Question.IsOk;

        public string AutomationName
        {
            get
            {
                var sb = new StringBuilder(Text);
                if (IsModified) sb.Append(", ").Append(Loc.Get("S.Editor.Badge.Modified"));
                if (IsOwn) sb.Append(", ").Append(Loc.Get("S.Editor.Badge.Own"));
                if (IsHidden) sb.Append(", ").Append(Loc.Get("S.Editor.Badge.Hidden"));
                if (HasConflict) sb.Append(", ").Append(Loc.Get("S.Editor.Badge.Conflict"));
                return sb.ToString();
            }
        }
    }

    public sealed class StatusChoice
    {
        public StatusChoice(string? status, string name)
        {
            Status = status;
            Name = name;
        }

        public string? Status { get; }
        public string Name { get; }
        public override string ToString() => Name;
    }

    /// <summary>"Сұрақтар редакторы": every question (hidden ones too) with search and filters. Kept while the app runs, so filters stay.</summary>
    public sealed partial class EditorListViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private readonly DialogService _dialogs;
        private readonly DispatcherTimer _debounce;
        private QuestionSearch? _search;
        private MergeResult? _searchFor;

        [ObservableProperty] private string _query = "";
        [ObservableProperty] private TopicFilter? _topic;
        [ObservableProperty] private StatusChoice? _status;
        [ObservableProperty] private bool _onlyModified;
        [ObservableProperty] private bool _onlyOwn;
        [ObservableProperty] private bool _onlyHidden;
        [ObservableProperty] private bool _onlyNoImage;
        [ObservableProperty] private bool _onlyConflicts;
        [ObservableProperty] private IReadOnlyList<EditorRow> _rows = Array.Empty<EditorRow>();
        [ObservableProperty] private string _countText = "";
        [ObservableProperty] private string? _archivedText;
        [ObservableProperty] private string? _conflictText;
        [ObservableProperty] private bool _isEmpty;

        public EditorListViewModel(AppState state, MainViewModel main, DialogService dialogs)
        {
            _state = state;
            _main = main;
            _dialogs = dialogs;
            _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _debounce.Tick += (_, __) => { _debounce.Stop(); Refresh(); };
            Statuses = new List<StatusChoice>
            {
                new StatusChoice(null, Loc.Get("S.Editor.Status.All")),
                new StatusChoice("ok", Loc.Get("S.Editor.Status.Ok")),
                new StatusChoice("needs_review", Loc.Get("S.Editor.Status.NeedsReview")),
            };
            _status = Statuses[0];
        }

        public override Section Section => Section.Editor;

        public List<TopicFilter> TopicFilters { get; } = new List<TopicFilter>();
        public List<StatusChoice> Statuses { get; }

        public override Task OnNavigatedTo()
        {
            if (TopicFilters.Count == 0)
            {
                TopicFilters.Add(new TopicFilter(null, Loc.Get("S.Search.AllTopics")));
                TopicFilters.AddRange(_state.SourceBank.Topics.Select(t => new TopicFilter(t, _state.TopicShortName(t))));
                OnPropertyChanged(nameof(TopicFilters));
                Topic = TopicFilters[0];
            }
            Refresh();
            return Task.CompletedTask;
        }

        partial void OnQueryChanged(string value) => Restart();
        partial void OnTopicChanged(TopicFilter? value) => Refresh();
        partial void OnStatusChanged(StatusChoice? value) => Refresh();
        partial void OnOnlyModifiedChanged(bool value) => Refresh();
        partial void OnOnlyOwnChanged(bool value) => Refresh();
        partial void OnOnlyHiddenChanged(bool value) => Refresh();
        partial void OnOnlyNoImageChanged(bool value) => Refresh();
        partial void OnOnlyConflictsChanged(bool value) => Refresh();

        private void Restart()
        {
            _debounce.Stop();
            _debounce.Start();
        }

        public void Refresh()
        {
            var m = _state.Merged;
            if (!ReferenceEquals(_searchFor, m))
            {
                _search = new QuestionSearch(m.All);
                _searchFor = m;
            }
            IEnumerable<Question> source = string.IsNullOrWhiteSpace(Query)
                ? m.All.Questions
                : _search!.Search(Query, null, int.MaxValue);
            var conflicts = new HashSet<string>(m.Conflicts.Select(c => c.Id), StringComparer.Ordinal);
            var withMedia = _state.QuestionsWithPicture;
            var rows = new List<EditorRow>();
            foreach (var q in source)
            {
                if (Topic?.Key != null && q.Topic != Topic.Key) continue;
                if (Status?.Status != null && !string.Equals(q.Status, Status.Status, StringComparison.Ordinal)) continue;
                var kind = m.KindOf(q.Id);
                bool hidden = m.IsHidden(q.Id);
                bool noImage = q.NeedsImage && !withMedia.Contains(q.Id);
                if (OnlyModified && kind != EditKind.Modified) continue;
                if (OnlyOwn && kind != EditKind.Own) continue;
                if (OnlyHidden && !hidden) continue;
                if (OnlyNoImage && !noImage) continue;
                if (OnlyConflicts && !conflicts.Contains(q.Id)) continue;
                rows.Add(new EditorRow(q, _state.TopicShortName(q.Topic), kind, hidden, conflicts.Contains(q.Id), noImage));
            }
            Rows = rows;
            IsEmpty = rows.Count == 0;
            CountText = Loc.Format("S.Editor.Count", rows.Count, m.All.Count);
            ArchivedText = m.Archived.Count > 0 ? Loc.Format("S.Editor.Archived", m.Archived.Count) : null;
            ConflictText = m.Conflicts.Count > 0 ? Loc.Format("S.Editor.Conflicts", m.Conflicts.Count) : null;
        }

        [RelayCommand]
        private Task Open(EditorRow? row)
            => row == null ? Task.CompletedTask : _main.Navigate<QuestionEditorViewModel>(e => e.Init(row.Question, null, BackToList));

        [RelayCommand]
        private Task NewQuestion() => _main.Navigate<QuestionEditorViewModel>(e => e.Init(null, null, BackToList));

        private Task BackToList() => _main.Show(this);

        [RelayCommand]
        private void ResolveConflicts()
        {
            EditorDialogs.ResolveConflicts(_state, _dialogs);
            Refresh();
        }

        [RelayCommand]
        private void Export()
        {
            var m = _state.Merged;
            int count = m.Edits.Values.Count(e => e.Kind == EditKind.Own || m.Source.Contains(e.Id));
            if (count == 0 && m.Hidden.Count == 0)
            {
                _dialogs.Info(Loc.Get("S.Editor.Export"), Loc.Get("S.Editor.ExportEmpty"));
                return;
            }
            var file = _dialogs.SaveFile(Loc.Get("S.Editor.FileFilter"), "pdd-edits-" + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".json");
            if (file == null) return;
            try
            {
                File.WriteAllText(file, _state.Edits.Export(m), new UTF8Encoding(false));
                _main.ShowToast(Loc.Format("S.Editor.ExportDone", count));
            }
            catch (Exception ex)
            {
                _state.Log.Error("Export of question edits failed", ex);
                _dialogs.Error(Loc.Get("S.Editor.ExportError"), ex);
            }
        }

        [RelayCommand]
        private async Task Import()
        {
            var file = _dialogs.OpenFile(Loc.Get("S.Editor.FileFilter"));
            if (file == null) return;
            await ImportFile(file);
        }

        public async Task ImportFile(string file)
        {
            try
            {
                var json = await Task.Run(() => File.ReadAllText(file, Encoding.UTF8));
                var m = _state.Merged;
                var preview = await Task.Run(() => _state.Edits.PreviewImport(json, m, _state.Validator));
                var report = new ImportReportViewModel(preview);
                if (preview.Failure.Length > 0)
                {
                    _dialogs.Warning(Loc.Get("S.Editor.ImportTitle"), Loc.Get("S.Editor.ImportBad"));
                    return;
                }
                if (!preview.CanApply)
                {
                    _dialogs.Info(Loc.Get("S.Editor.ImportTitle"), Loc.Get("S.Editor.ImportNothing"), report);
                    return;
                }
                if (!_dialogs.Confirm(Loc.Get("S.Editor.ImportTitle"), Loc.Get("S.Editor.ImportQuestion"), Loc.Get("S.Editor.ImportApply"), body: report)) return;
                int n = _state.Edits.ApplyImport(preview, m);
                _state.RefreshEdits();
                Refresh();
                _main.ShowToast(Loc.Format("S.Editor.ImportDone", n));
            }
            catch (Exception ex)
            {
                _state.Log.Error("Import of question edits failed", ex);
                _dialogs.Error(Loc.Get("S.Editor.ImportError"), ex);
            }
        }

        public override Task<bool> HandleDrop(string[] files)
        {
            var json = files.FirstOrDefault(f => string.Equals(Path.GetExtension(f), ".json", StringComparison.OrdinalIgnoreCase));
            if (json == null) return Task.FromResult(false);
            _ = ImportFile(json);
            return Task.FromResult(true);
        }
    }

    /// <summary>Import preview shown in the confirmation dialog.</summary>
    public sealed class ImportReportViewModel
    {
        public ImportReportViewModel(ImportPreview p)
        {
            Summary = Loc.Format("S.Editor.ImportSummary", p.Count(ImportAction.AddOwn), p.Count(ImportAction.UpdateOwn), p.Count(ImportAction.Override),
                p.Count(ImportAction.Unchanged), p.Count(ImportAction.Rejected));
            HideText = p.Hide.Count > 0 ? Loc.Format("S.Editor.ImportHide", p.Hide.Count) : null;
            Lines = p.Items.Select(Line).ToList();
        }

        public string Summary { get; }
        public string? HideText { get; }
        public IReadOnlyList<string> Lines { get; }

        private static string Line(ImportItem i)
        {
            string id = i.SourceId.Length > 0 ? i.SourceId : "—";
            switch (i.Action)
            {
                case ImportAction.AddOwn: return Loc.Format("S.Editor.ImportLine.AddOwn", id, i.TargetId);
                case ImportAction.UpdateOwn: return Loc.Format("S.Editor.ImportLine.UpdateOwn", id);
                case ImportAction.Override: return Loc.Format("S.Editor.ImportLine.Override", id);
                case ImportAction.Unchanged: return Loc.Format("S.Editor.ImportLine.Unchanged", id);
                default:
                    var reason = i.Issues.Where(x => x.IsError).Select(EditorText.Issue).FirstOrDefault() ?? Loc.Get("S.Editor.ImportLine.NoId");
                    return Loc.Format("S.Editor.ImportLine.Rejected", id, reason);
            }
        }
    }

    /// <summary>Kazakh texts for editor problems.</summary>
    public static class EditorText
    {
        public static string Issue(ValidationIssue i)
            => Loc.Format("S.Editor.Issue." + i.Code, i.Option + 1, i.Arg, Math.Round(i.Score * 100).ToString(System.Globalization.CultureInfo.InvariantCulture));

        public static string HistoryAction(string action)
        {
            var key = "S.Editor.History." + action;
            var s = Loc.Get(key);
            return s == "…" || string.IsNullOrEmpty(s) ? action : s;
        }
    }
}
