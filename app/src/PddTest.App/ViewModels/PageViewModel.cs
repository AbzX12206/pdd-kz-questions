using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PddTest.App.ViewModels
{
    public enum Section
    {
        Home,
        Exam,
        Practice,
        Errors,
        Favorites,
        Stats,
        Media,
        Settings,
        Search,
        Editor,
        Signs,
        PddText,
        FirstAid,
    }

    /// <summary>Base for screens shown in the main window.</summary>
    public abstract class PageViewModel : ObservableObject
    {
        private bool _isBusy;
        private string? _errorText;

        /// <summary>Navigation item highlighted while this page is shown.</summary>
        public abstract Section Section { get; }

        public bool IsBusy
        {
            get => _isBusy;
            set => SetProperty(ref _isBusy, value);
        }

        /// <summary>Error state text shown on the page (null when there is no error).</summary>
        public string? ErrorText
        {
            get => _errorText;
            set => SetProperty(ref _errorText, value);
        }

        public virtual Task OnNavigatedTo() => Task.CompletedTask;

        public virtual void OnNavigatedFrom()
        {
        }

        /// <summary>Keyboard shortcuts of the page. Return true when handled.</summary>
        public virtual bool HandleKey(Key key, ModifierKeys modifiers) => false;

        /// <summary>Files dropped on the window while this page is shown.</summary>
        public virtual Task<bool> HandleDrop(string[] files) => Task.FromResult(false);
    }
}
