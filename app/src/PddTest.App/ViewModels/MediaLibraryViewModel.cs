using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Media;
using PddTest.Core.Sessions;
using PddTest.Core.Storage;

namespace PddTest.App.ViewModels
{
    public sealed class MediaRow
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public string ThumbPath { get; set; } = "";
        public string Path { get; set; } = "";
        public bool IsVideo { get; set; }
        public string Info { get; set; } = "";
        public string Links { get; set; } = "";
    }

    public sealed class NoImageRow
    {
        public NoImageRow(QuestionRow q, string fileHint)
        {
            Row = q;
            FileHint = fileHint;
        }

        public QuestionRow Row { get; }
        public string Text => Row.Text;
        public string TopicName => Row.TopicName;

        /// <summary>File name to use for the folder import (the question id is shown only here, for naming files).</summary>
        public string FileHint { get; }
    }

    /// <summary>Preview shown before a folder import.</summary>
    public sealed class BulkPreviewViewModel
    {
        public BulkPreviewViewModel(BulkPlan plan, AppState state)
        {
            Summary = Loc.Format("S.Bulk.Summary", plan.FileCount, plan.QuestionCount, plan.LinkCount);
            Items = plan.Items.Take(300).Select(i => i.FileName + "  →  " + (i.Kind == BulkMatchKind.SignCode
                ? Loc.Format("S.Bulk.ToSign", i.Key, i.QuestionIds.Count)
                : Loc.Format("S.Bulk.ToQuestion", Short(state.Bank.Find(i.Key)?.Text ?? "")))).ToList();
            Skipped = plan.Skipped.Take(300).Select(s => s.FileName + " — " + Loc.Get("S.Bulk.Skip." + s.Reason)).ToList();
            SkippedTitle = Loc.Format("S.Bulk.SkippedTitle", plan.Skipped.Count);
        }

        public string Summary { get; }
        public List<string> Items { get; }
        public List<string> Skipped { get; }
        public string SkippedTitle { get; }
        public bool HasSkipped => Skipped.Count > 0;

        private static string Short(string s) => s.Length > 70 ? s.Substring(0, 70) + "…" : s;
    }

    public sealed partial class MediaLibraryViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private readonly DialogService _dialogs;
        private readonly MediaActions _actions;

        [ObservableProperty] private int _tab;
        [ObservableProperty] private bool _isEmptyLibrary;
        [ObservableProperty] private string _summaryText = "";
        [ObservableProperty] private string _noImageText = "";

        public MediaLibraryViewModel(AppState state, MainViewModel main, DialogService dialogs, MediaActions actions)
        {
            _state = state;
            _main = main;
            _dialogs = dialogs;
            _actions = actions;
        }

        public override Section Section => Section.Media;

        public ObservableCollection<MediaRow> Items { get; } = new ObservableCollection<MediaRow>();
        public ObservableCollection<NoImageRow> NoImage { get; } = new ObservableCollection<NoImageRow>();

        public override async Task OnNavigatedTo()
        {
            IsBusy = true;
            var data = await Task.Run(() =>
            {
                var media = _state.Store.GetAllMedia();
                var links = _state.Store.GetAllLinks().GroupBy(l => l.MediaId).ToDictionary(g => g.Key, g => g.Count());
                return (media, links);
            });
            Items.Clear();
            long total = 0;
            foreach (var m in data.media)
            {
                total += m.Size;
                data.links.TryGetValue(m.Id, out var n);
                Items.Add(new MediaRow
                {
                    Id = m.Id,
                    Name = m.OriginalName,
                    Path = _state.Media.PathOf(m),
                    ThumbPath = m.Kind == MediaKind.Image ? _state.Media.ThumbPathOf(m) : "",
                    IsVideo = m.Kind == MediaKind.Video,
                    Info = Info(m),
                    Links = n == 0 ? Loc.Get("S.Media.NotLinked") : Loc.Format("S.Media.LinkedTo", n),
                });
            }
            IsEmptyLibrary = Items.Count == 0;
            SummaryText = Loc.Format("S.Media.Summary", Items.Count, Loc.Size(total));

            NoImage.Clear();
            foreach (var q in _state.QuestionsWithoutImage())
                NoImage.Add(new NoImageRow(new QuestionRow(q, _state.TopicShortName(q.Topic)), q.Id + ".png"));
            NoImageText = Loc.Format("S.Media.NoImageCount", NoImage.Count, _state.Bank.Questions.Count(q => q.NeedsImage));
            IsBusy = false;
        }

        private static string Info(MediaItem m)
        {
            var kind = Loc.Get(m.Kind == MediaKind.Video ? "S.Media.Video" : "S.Media.Image");
            var parts = new List<string> { kind, Loc.Size(m.Size) };
            if (m.Width.HasValue && m.Height.HasValue) parts.Add(m.Width + "×" + m.Height);
            if (m.DurationMs.HasValue) parts.Add(Loc.Duration(TimeSpan.FromMilliseconds(m.DurationMs.Value)));
            return string.Join(" · ", parts);
        }

        [RelayCommand]
        private async Task AddFiles()
        {
            var files = _dialogs.OpenFiles(MediaActions.FileFilter, true);
            if (files.Length == 0) return;
            int n = await _actions.ImportAndLink(files, null);
            if (n > 0) _main.ShowToast(Loc.Format("S.Media.Added", n));
            await OnNavigatedTo();
        }

        public override async Task<bool> HandleDrop(string[] files)
        {
            var dirs = files.Where(Directory.Exists).ToList();
            if (dirs.Count > 0)
            {
                await ImportFolderPath(dirs[0]);
                return true;
            }
            int n = await _actions.ImportAndLink(files, null);
            if (n > 0) _main.ShowToast(Loc.Format("S.Media.Added", n));
            await OnNavigatedTo();
            return true;
        }

        [RelayCommand]
        private async Task ImportFolder()
        {
            var dir = _dialogs.PickFolder(Loc.Get("S.Bulk.PickFolder"));
            if (dir != null) await ImportFolderPath(dir);
        }

        private async Task ImportFolderPath(string dir)
        {
            BulkPlan plan;
            try
            {
                plan = await Task.Run(() => BulkImport.Plan(Directory.EnumerateFiles(dir), _state.Bank));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _dialogs.Error(Loc.Get("S.Bulk.FolderError"), ex);
                return;
            }
            var preview = new BulkPreviewViewModel(plan, _state);
            if (plan.FileCount == 0)
            {
                _dialogs.Info(Loc.Get("S.Bulk.Title"), Loc.Get("S.Bulk.Nothing"), preview);
                return;
            }
            if (!_dialogs.Confirm(Loc.Get("S.Bulk.Title"), Loc.Get("S.Bulk.Question"), Loc.Get("S.Bulk.Apply"), body: preview)) return;

            IsBusy = true;
            BulkApplyResult res;
            try
            {
                long max = _state.MaxMediaBytes;
                res = await Task.Run(() => BulkImport.Apply(_state.Media, plan, max));
            }
            finally
            {
                IsBusy = false;
            }
            _state.RefreshMediaSet();
            if (res.Failed.Count > 0) _dialogs.Warning(Loc.Get("S.Media.ImportProblems"), MediaActions.Describe(res.Failed));
            _main.ShowToast(Loc.Format("S.Bulk.Done", res.Imported + res.Duplicates, res.Links), () =>
            {
                BulkImport.Undo(_state.Media, res.Undo);
                _state.RefreshMediaSet();
                _main.ShowToast(Loc.Get("S.Bulk.Undone"));
                _ = OnNavigatedTo();
            });
            await OnNavigatedTo();
        }

        [RelayCommand]
        private async Task ExportPackage()
        {
            if (Items.Count == 0) return;
            var file = _dialogs.SaveFile(Loc.Get("S.Media.PackageFilter") + "|*.zip", "pdd-media.zip");
            if (file == null) return;
            IsBusy = true;
            try
            {
                int n = await Task.Run(() => MediaPackage.Export(_state.Media, file));
                _main.ShowToast(Loc.Format("S.Media.Exported", n));
            }
            catch (Exception ex)
            {
                _state.Log.Error("Media package export failed", ex);
                _dialogs.Error(Loc.Get("S.Media.ExportError"), ex);
            }
            finally
            {
                IsBusy = false;
            }
        }

        [RelayCommand]
        private async Task ImportPackage()
        {
            var file = _dialogs.OpenFile(Loc.Get("S.Media.PackageFilter") + "|*.zip");
            if (file == null) return;
            IsBusy = true;
            try
            {
                long max = _state.MaxMediaBytes;
                var r = await Task.Run(() => MediaPackage.Import(_state.Media, file, max));
                _state.RefreshMediaSet();
                if (r.InvalidPackage) _dialogs.Warning(Loc.Get("S.Media.PackageTitle"), Loc.Get("S.Media.PackageInvalid"));
                else _dialogs.Info(Loc.Get("S.Media.PackageTitle"), Loc.Format("S.Media.PackageResult", r.Imported, r.Duplicates, r.Links, r.Skipped));
            }
            catch (Exception ex)
            {
                _state.Log.Error("Media package import failed", ex);
                _dialogs.Error(Loc.Get("S.Media.PackageInvalid"), ex);
            }
            finally
            {
                IsBusy = false;
            }
            await OnNavigatedTo();
        }

        [RelayCommand]
        private async Task Delete(MediaRow? row)
        {
            if (row == null) return;
            if (!_dialogs.Confirm(Loc.Get("S.Media.DeleteTitle"), Loc.Format("S.Media.DeleteText", row.Name), Loc.Get("S.Common.Delete"), danger: true)) return;
            await Task.Run(() => _state.Media.Delete(row.Id));
            ImageCache.Clear();
            _state.RefreshMediaSet();
            await OnNavigatedTo();
        }

        [RelayCommand]
        private void Open(MediaRow? row)
        {
            if (row != null && !row.IsVideo) _main.OpenImage(row.Path);
        }

        [RelayCommand]
        private async Task OpenQuestion(NoImageRow? row)
        {
            if (row == null) return;
            var list = NoImage.Select(r => r.Row.Question).ToList();
            await _main.StartQuiz(_state.Study.CreateFromQuestions(QuizMode.Search, list, list.IndexOf(row.Row.Question)));
        }
    }
}
