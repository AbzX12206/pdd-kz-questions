using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Questions;
using PddTest.Core.Storage;

namespace PddTest.App.ViewModels
{
    /// <summary>Report shown before a new questions.json replaces the current one.</summary>
    public sealed class UpdateReportViewModel
    {
        public UpdateReportViewModel(UpdatePreview p)
        {
            var r = p.Result;
            Summary = r.Success
                ? Loc.Format("S.Update.Summary", r.AcceptedCount, r.Rejected.Count)
                : Loc.Get("S.Update.Fail." + r.Failure);
            Edition = r.Success ? Loc.Format("S.Update.Edition", string.IsNullOrEmpty(r.Bank.PddEdition) ? "—" : r.Bank.PddEdition, r.Bank.OkQuestions.Count) : "";
            Changes = r.Success ? Loc.Format("S.Update.Changes", p.AddedIds, p.RemovedIds) : "";
            Reasons = r.Rejected
                .GroupBy(x => x.Reason)
                .Select(g => Loc.Format("S.Update.ReasonLine", Loc.Get("S.Reject." + g.Key), g.Count(),
                    string.Join(", ", g.Take(5).Select(x => x.Id ?? ("#" + (x.Index + 1))))))
                .ToList();
        }

        public string Summary { get; }
        public string Edition { get; }
        public string Changes { get; }
        public List<string> Reasons { get; }
        public bool HasReasons => Reasons.Count > 0;
    }

    public sealed partial class SettingsViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private readonly DialogService _dialogs;
        private readonly ThemeService _theme;
        private bool _loading;

        [ObservableProperty] private int _examQuestionCount;
        [ObservableProperty] private int _examMinutes;
        [ObservableProperty] private double _passPercent;
        [ObservableProperty] private bool _shuffleOptions;
        [ObservableProperty] private bool _examIncludeWithoutImage;
        [ObservableProperty] private int _maxMediaMegabytes;
        [ObservableProperty] private ThemeMode _selectedTheme;
        [ObservableProperty] private int _textScale;
        [ObservableProperty] private bool _animations;
        [ObservableProperty] private string _lowEnd = "Auto";
        [ObservableProperty] private string _markersText = "";
        [ObservableProperty] private string _lowEndAutoText = "";

        [ObservableProperty] private string _appVersion = "";
        [ObservableProperty] private string _baseEdition = "";
        [ObservableProperty] private string _baseCount = "";
        [ObservableProperty] private string _baseSource = "";
        [ObservableProperty] private string _baseDate = "";
        [ObservableProperty] private string _dataFolder = "";
        [ObservableProperty] private bool _isUserBase;

        public SettingsViewModel(AppState state, MainViewModel main, DialogService dialogs, ThemeService theme)
        {
            _state = state;
            _main = main;
            _dialogs = dialogs;
            _theme = theme;
        }

        public override Section Section => Section.Settings;

        public IReadOnlyList<int> TextScales { get; } = new[] { 100, 110, 120, 130, 140, 150 };

        public override Task OnNavigatedTo()
        {
            _loading = true;
            var s = _state.Settings;
            ExamQuestionCount = s.ExamQuestionCount;
            ExamMinutes = s.ExamMinutes;
            PassPercent = s.PassPercent;
            ShuffleOptions = s.ShuffleOptions;
            ExamIncludeWithoutImage = s.ExamIncludeWithoutImage;
            MaxMediaMegabytes = s.MaxMediaMegabytes;
            SelectedTheme = s.Theme;
            TextScale = s.TextScale;
            Animations = s.Animations;
            LowEnd = s.LowEndMode == null ? "Auto" : s.LowEndMode.Value ? "On" : "Off";
            LowEndAutoText = Loc.Get(ThemeService.NoHardwareRendering ? "S.Settings.LowEndAutoOn" : "S.Settings.LowEndAutoOff");
            MarkersText = string.Join(Environment.NewLine, s.PinnedMarkers ?? _state.DefaultMarkers.ToList());
            _loading = false;
            RefreshAbout();
            return Task.CompletedTask;
        }

        private void RefreshAbout()
        {
            AppVersion = AppState.AppVersion;
            var bank = _state.Bank;
            BaseEdition = string.IsNullOrEmpty(bank.PddEdition) ? "—" : bank.PddEdition;
            BaseCount = Loc.Format("S.About.CountValue", bank.Count, bank.OkQuestions.Count);
            IsUserBase = _state.Source.Origin == QuestionOrigin.UserUpdate;
            BaseSource = Loc.Get(IsUserBase ? "S.About.SourceUser" : "S.About.SourceBundled");
            BaseDate = Loc.Date(_state.Source.FileDate);
            DataFolder = _state.Paths.Root;
        }

        partial void OnExamQuestionCountChanged(int value) => Save();
        partial void OnExamMinutesChanged(int value) => Save();
        partial void OnPassPercentChanged(double value) => Save();
        partial void OnShuffleOptionsChanged(bool value) => Save();
        partial void OnExamIncludeWithoutImageChanged(bool value) => Save();
        partial void OnMaxMediaMegabytesChanged(int value) => Save();
        partial void OnSelectedThemeChanged(ThemeMode value) => Save(applyTheme: true);
        partial void OnTextScaleChanged(int value) => Save(applyTheme: true);
        partial void OnAnimationsChanged(bool value) => Save(applyTheme: true);
        partial void OnLowEndChanged(string value) => Save(applyTheme: true);

        private void Save(bool applyTheme = false)
        {
            if (_loading) return;
            var s = _state.Settings.Clone();
            s.ExamQuestionCount = ExamQuestionCount;
            s.ExamMinutes = ExamMinutes;
            s.PassPercent = PassPercent;
            s.ShuffleOptions = ShuffleOptions;
            s.ExamIncludeWithoutImage = ExamIncludeWithoutImage;
            s.MaxMediaMegabytes = MaxMediaMegabytes;
            s.Theme = SelectedTheme;
            s.TextScale = TextScale;
            s.Animations = Animations;
            s.LowEndMode = LowEnd == "Auto" ? (bool?)null : LowEnd == "On";
            _state.SaveSettings(s);
            if (applyTheme)
            {
                _theme.Apply(_state.Settings);
                _state.LowEndActive = ThemeService.IsLowEnd(_state.Settings);
                ImageCache.Capacity = _state.LowEndActive ? 60 : 300;
            }
        }

        [RelayCommand]
        private void SaveMarkers()
        {
            var list = (MarkersText ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
            var s = _state.Settings.Clone();
            s.PinnedMarkers = list.Count == 0 ? null : list;
            _state.SaveSettings(s);
            _main.ShowToast(Loc.Get("S.Settings.MarkersSaved"));
        }

        [RelayCommand]
        private void ResetMarkers()
        {
            var s = _state.Settings.Clone();
            s.PinnedMarkers = null;
            _state.SaveSettings(s);
            MarkersText = string.Join(Environment.NewLine, _state.DefaultMarkers);
            _main.ShowToast(Loc.Get("S.Settings.MarkersReset"));
        }

        [RelayCommand]
        private async Task UpdateBase()
        {
            var file = _dialogs.OpenFile(Loc.Get("S.Update.Filter") + "|*.json");
            if (file == null) return;
            var preview = await Task.Run(() => _state.Source.Preview(file));
            var report = new UpdateReportViewModel(preview);
            if (!preview.CanApply)
            {
                _dialogs.Warning(Loc.Get("S.Update.Title"), report.Summary);
                return;
            }
            if (!_dialogs.Confirm(Loc.Get("S.Update.Title"), Loc.Get("S.Update.Question"), Loc.Get("S.Update.Apply"), body: report)) return;
            try
            {
                await Task.Run(() => BackupManager.Create(_state.Store, _state.Paths.BackupsDir, DateTime.Now));
                var loaded = await Task.Run(() => _state.Source.Apply(preview));
                _state.SetBank(loaded);
                _state.RefreshMediaSet();
                RefreshAbout();
                _main.ShowToast(Loc.Format("S.Update.Done", loaded.AcceptedCount));
                // Edited questions whose source text changed: keep mine / take new / later.
                EditorDialogs.ResolveConflicts(_state, _dialogs);
            }
            catch (Exception ex)
            {
                _state.Log.Error("Question base update failed", ex);
                _dialogs.Error(Loc.Get("S.Update.Error"), ex);
            }
        }

        [RelayCommand]
        private async Task ResetBase()
        {
            if (!_dialogs.Confirm(Loc.Get("S.Update.ResetTitle"), Loc.Get("S.Update.ResetText"), Loc.Get("S.Update.Reset"))) return;
            var loaded = await Task.Run(() => _state.Source.ResetToBundled());
            _state.SetBank(loaded);
            _state.RefreshMediaSet();
            RefreshAbout();
            EditorDialogs.ResolveConflicts(_state, _dialogs);
        }

        [RelayCommand]
        private async Task BackupNow()
        {
            try
            {
                await Task.Run(() => BackupManager.Create(_state.Store, _state.Paths.BackupsDir, DateTime.Now));
                _main.ShowToast(Loc.Get("S.Settings.BackupDone"));
            }
            catch (Exception ex)
            {
                _state.Log.Error("Manual backup failed", ex);
                _dialogs.Error(Loc.Get("S.Settings.BackupError"), ex);
            }
        }

        [RelayCommand]
        private void OpenDataFolder()
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + _state.Paths.Root + "\"") { UseShellExecute = true }); }
            catch (Exception ex) { _state.Log.Error("Could not open data folder", ex); }
        }
    }
}
