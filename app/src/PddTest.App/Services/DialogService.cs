using System;
using System.Linq;
using System.Windows;
using Microsoft.Win32;
using PddTest.App.Views;

namespace PddTest.App.Services
{
    /// <summary>Modal dialogs and file pickers. In screenshot/test mode dialogs answer automatically.</summary>
    public sealed class DialogService
    {
        /// <summary>When set, dialogs are not shown and return this answer (screenshot runs).</summary>
        public bool? AutoAnswer { get; set; }

        public bool Confirm(string title, string message, string okText, string? cancelText = null, bool danger = false, object? body = null)
            => Show(DialogKind.Question, title, message, body, okText, cancelText ?? Loc.Get("S.Common.Cancel"), danger, null);

        /// <summary>Three answers: 0 = <paramref name="okText"/>, 1 = <paramref name="altText"/>, -1 = <paramref name="cancelText"/> or closed.</summary>
        public int Choose(string title, string message, object? body, string okText, string altText, string cancelText, bool wide = false)
        {
            if (AutoAnswer.HasValue) return AutoAnswer.Value ? 0 : -1;
            var dlg = Create();
            dlg.Setup(DialogKind.Question, title, message, body, okText, cancelText, false, null);
            dlg.SetupAlt(altText, wide);
            return dlg.ShowDialog() == true ? dlg.Choice : -1;
        }

        /// <summary>Info dialog for long content (side-by-side texts, history).</summary>
        public bool ShowWide(string title, string message, object? body, string okText, string? cancelText = null)
        {
            if (AutoAnswer.HasValue) return AutoAnswer.Value;
            var dlg = Create();
            dlg.Setup(DialogKind.Info, title, message, body, okText, cancelText, false, null);
            dlg.SetupAlt(null, true);
            return dlg.ShowDialog() == true;
        }

        private static DialogWindow Create()
        {
            var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;
            var dlg = new DialogWindow();
            if (owner != null && owner.IsVisible && !ReferenceEquals(owner, dlg)) dlg.Owner = owner;
            else dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return dlg;
        }

        public void Info(string title, string message, object? body = null)
            => Show(DialogKind.Info, title, message, body, Loc.Get("S.Common.Ok"), null, false, null);

        public void Warning(string title, string message)
            => Show(DialogKind.Warning, title, message, null, Loc.Get("S.Common.Ok"), null, false, null);

        /// <summary>Plain Kazakh message; the technical detail is hidden behind "Толығырақ".</summary>
        public void Error(string message, Exception? ex = null)
            => Show(DialogKind.Error, Loc.Get("S.Error.Title"), message, null, Loc.Get("S.Common.Ok"), null, false,
                ex == null ? null : PddTest.Core.Common.FileLog.Scrub(ex.GetType().Name + ": " + ex.Message));

        private bool Show(DialogKind kind, string title, string message, object? body, string ok, string? cancel, bool danger, string? details)
        {
            if (AutoAnswer.HasValue) return AutoAnswer.Value;
            var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;
            var dlg = new DialogWindow();
            if (owner != null && owner.IsVisible && !ReferenceEquals(owner, dlg)) dlg.Owner = owner;
            else dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dlg.Setup(kind, title, message, body, ok, cancel, danger, details);
            return dlg.ShowDialog() == true;
        }

        public string[] OpenFiles(string filter, bool multiple)
        {
            if (AutoAnswer.HasValue) return Array.Empty<string>();
            var d = new OpenFileDialog { Filter = filter, Multiselect = multiple, CheckFileExists = true };
            return d.ShowDialog(Application.Current.MainWindow) == true ? d.FileNames : Array.Empty<string>();
        }

        public string? OpenFile(string filter)
            => OpenFiles(filter, false).FirstOrDefault();

        public string? SaveFile(string filter, string defaultName)
        {
            if (AutoAnswer.HasValue) return null;
            var d = new SaveFileDialog { Filter = filter, FileName = defaultName, OverwritePrompt = true };
            return d.ShowDialog(Application.Current.MainWindow) == true ? d.FileName : null;
        }

        public string? PickFolder(string description)
        {
            if (AutoAnswer.HasValue) return null;
            using var d = new System.Windows.Forms.FolderBrowserDialog { Description = description, ShowNewFolderButton = false };
            return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null;
        }
    }
}
