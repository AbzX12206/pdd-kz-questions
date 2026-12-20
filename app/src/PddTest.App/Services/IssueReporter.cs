using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using PddTest.Core.Editing;
using PddTest.Core.Questions;
using PddTest.Core.Reports;
using PddTest.Core.Signs;

namespace PddTest.App.Services
{
    /// <summary>
    /// «Қате туралы хабарлау»: shows what will be sent and, only after the user presses «Ашу», opens the new-issue page
    /// in the default browser. «Көшіру» puts the same text on the clipboard. Nothing is sent by the app itself.
    /// </summary>
    public sealed class IssueReporter
    {
        private readonly AppState _state;
        private readonly DialogService _dialogs;

        public IssueReporter(AppState state, DialogService dialogs)
        {
            _state = state;
            _dialogs = dialogs;
        }

        /// <summary>The user's own questions are not in the repository: no report for them.</summary>
        public bool CanReport(Question? q)
            => q != null && _state.Config.IssueReport.IsUsable && !QuestionEdit.IsOwnId(q!.Id) && _state.EditKindOf(q!.Id) != EditKind.Own
               && _state.SourceBank.Find(q!.Id) != null;

        public bool CanReport(SignRecord? s) => s != null && _state.Config.IssueReport.IsUsable;

        /// <summary>The report describes the question as it is in the base, not the user's changes to it.</summary>
        public IssueReport? BuildFor(Question q)
        {
            if (!CanReport(q)) return null;
            var original = _state.SourceBank.Find(q.Id) ?? q;
            return IssueReportBuilder.ForQuestion(_state.Config.IssueReport, original, _state.TopicName(original.Topic),
                AppState.AppVersion, Edition(original.PddEdition));
        }

        public IssueReport? BuildFor(SignRecord s)
            => CanReport(s) ? IssueReportBuilder.ForSign(_state.Config.IssueReport, s, AppState.AppVersion, Edition(null)) : null;

        private string Edition(string? fromQuestion)
            => !string.IsNullOrWhiteSpace(fromQuestion) ? fromQuestion! : _state.Config.PddEdition;

        public void Report(Question? q, Action<string> toast)
        {
            if (q == null) return;
            var r = BuildFor(q);
            if (r != null) Show(r, Loc.Get("S.Report.QuestionText"), toast);
        }

        public void Report(SignRecord? s, Action<string> toast)
        {
            if (s == null) return;
            var r = BuildFor(s);
            if (r != null) Show(r, Loc.Get("S.Report.SignText"), toast);
        }

        private void Show(IssueReport r, string message, Action<string> toast)
        {
            // Screenshot and test runs answer dialogs automatically: never open a browser there.
            if (_dialogs.AutoAnswer.HasValue) return;
            var preview = new TextBox
            {
                Text = r.ClipboardText,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 260,
                MinWidth = 420,
                Margin = new Thickness(0, 8, 0, 0),
            };
            System.Windows.Automation.AutomationProperties.SetName(preview, Loc.Get("S.Report.Preview"));
            if (r.Shortened) message += "\n" + Loc.Get("S.Report.Shortened");
            int choice = _dialogs.Choose(Loc.Get("S.Report.Title"), message, preview,
                Loc.Get("S.Report.Open"), Loc.Get("S.Report.Copy"), Loc.Get("S.Report.Cancel"), wide: true);
            if (choice == 0) Open(r, toast);
            else if (choice == 1) Copy(r, toast);
        }

        private void Open(IssueReport r, Action<string> toast)
        {
            try
            {
                Process.Start(new ProcessStartInfo(r.Url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _state.Log.Error("Could not open the browser for an error report", ex);
                if (Copy(r, null)) _dialogs.Warning(Loc.Get("S.Report.Title"), Loc.Get("S.Report.NoBrowser"));
                else _dialogs.Error(Loc.Get("S.Report.NoBrowser"), ex);
            }
        }

        private bool Copy(IssueReport r, Action<string>? toast)
        {
            try
            {
                Clipboard.SetText(r.ClipboardText);
                toast?.Invoke(Loc.Get("S.Report.Copied"));
                return true;
            }
            catch (Exception ex)
            {
                _state.Log.Error("Could not copy the error report", ex);
                _dialogs.Error(Loc.Get("S.Report.CopyFailed"), ex);
                return false;
            }
        }
    }
}
