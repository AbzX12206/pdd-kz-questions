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
using PddTest.Core.Questions;
using PddTest.Core.Sessions;
using PddTest.Core.Signs;

namespace PddTest.App.ViewModels
{
    public enum SignFilter
    {
        All,
        Signs,
        Markings,
    }

    /// <summary>A row of the sign reference.</summary>
    public sealed class SignRowViewModel
    {
        private readonly SignImages _images;
        private ImageSource? _image;
        private bool _imageLoaded;

        public SignRowViewModel(SignRecord record, SignImages images, int questionCount)
        {
            Record = record;
            _images = images;
            QuestionCount = questionCount;
        }

        public SignRecord Record { get; }
        public string Code => Record.Code;
        public string Name => Record.Name;
        public string GroupName => Record.GroupName;
        public int QuestionCount { get; }

        /// <summary>Only verified pictures are shown; the rest are not yet compared with the official image.</summary>
        public bool ShowPicture => Record.IsUsable && Image != null;

        public ImageSource? Image
        {
            get
            {
                if (!_imageLoaded)
                {
                    _imageLoaded = true;
                    _image = Record.IsUsable ? _images.Get(Record) : null;
                }
                return _image;
            }
        }

        public string KindText => Loc.Get(Record.Kind == SignKind.Sign ? "S.Signs.KindSign" : "S.Signs.KindMarking");
        public string AutomationName => Loc.Format("S.Signs.RowName", Code, Name);
        public string PictureName => Loc.Format(Record.Kind == SignKind.Sign ? "S.Signs.PictureName" : "S.Signs.MarkingPictureName", Code, Name);
    }

    /// <summary>"Белгілер": signs and markings by group, search, filter and a card with the related questions.</summary>
    public sealed partial class SignsViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private List<SignRowViewModel> _all = new List<SignRowViewModel>();

        [ObservableProperty] private string _searchText = "";
        [ObservableProperty] private SignFilter _filter = SignFilter.All;
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection))] private SignRowViewModel? _selected;
        [ObservableProperty] private string _countText = "";
        [ObservableProperty] private bool _isEmptyList;
        [ObservableProperty] private List<QuestionRow> _related = new List<QuestionRow>();
        [ObservableProperty] private string _verifiedText = "";
        [ObservableProperty] private string _relatedTitle = "";
        [ObservableProperty] private bool _canPractice;

        public SignsViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
        }

        public override Section Section => Section.Signs;

        public ObservableCollection<SignRowViewModel> Items { get; } = new ObservableCollection<SignRowViewModel>();

        public bool HasSelection => Selected != null;

        /// <summary>Select a sign when the page opens (screenshots, links from questions).</summary>
        public string? SelectKey { get; set; }

        public override async Task OnNavigatedTo()
        {
            var cat = _state.Signs;
            var questions = _state.Bank.OkQuestions;
            var counts = await Task.Run(() =>
            {
                var d = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var q in questions)
                    foreach (var r in cat.ForQuestion(q))
                        d[r.Key] = d.TryGetValue(r.Key, out var n) ? n + 1 : 1;
                return d;
            });
            _all = cat.All.Select(r => new SignRowViewModel(r, _state.SignImages, counts.TryGetValue(r.Key, out var n) ? n : 0)).ToList();
            var usable = cat.Usable.Count();
            VerifiedText = Loc.Format("S.Signs.VerifiedCount", usable, cat.All.Count(r => r.HasPicture), cat.All.Count);
            CanPractice = SignQuizBuilder.Eligible(cat).Count > 0;
            Apply();
            if (SelectKey != null) Selected = _all.FirstOrDefault(r => r.Record.Key == SelectKey);
            Selected ??= Items.FirstOrDefault();
        }

        partial void OnSearchTextChanged(string value) => Apply();

        partial void OnFilterChanged(SignFilter value) => Apply();

        partial void OnSelectedChanged(SignRowViewModel? value)
        {
            if (value == null)
            {
                Related = new List<QuestionRow>();
                RelatedTitle = "";
                return;
            }
            Related = _state.Signs.QuestionsFor(value.Record, _state.Bank.OkQuestions)
                .Select(q => new QuestionRow(q, _state.TopicShortName(q.Topic))).ToList();
            RelatedTitle = Loc.Format("S.Signs.Related", Related.Count);
        }

        private void Apply()
        {
            var words = Normalize(SearchText).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var list = _all.Where(r =>
                    (Filter == SignFilter.All || (Filter == SignFilter.Signs) == (r.Record.Kind == SignKind.Sign)) &&
                    words.All(w => r.Code.StartsWith(w, StringComparison.Ordinal) || Normalize(r.Name).Contains(w)))
                .ToList();
            var keep = Selected;
            Items.Clear();
            foreach (var r in list) Items.Add(r);
            IsEmptyList = Items.Count == 0;
            CountText = Loc.Format("S.Signs.Count", Items.Count);
            Selected = keep != null && Items.Contains(keep) ? keep : Items.FirstOrDefault();
        }

        private static string Normalize(string s) => (s ?? "").Trim().ToLowerInvariant().Replace('ё', 'е');

        [RelayCommand]
        private void SetFilter(SignFilter f) => Filter = f;

        [RelayCommand]
        private void ClearSearch() => SearchText = "";

        [RelayCommand]
        private async Task OpenQuestion(QuestionRow? row)
        {
            if (row == null) return;
            var list = Related.Select(r => r.Question).ToList();
            await _main.StartQuiz(_state.Study.CreateFromQuestions(QuizMode.Search, list, list.IndexOf(row.Question)));
        }

        [RelayCommand]
        private Task OpenRule()
        {
            var r = Selected?.Record.RuleRef;
            if (string.IsNullOrWhiteSpace(r)) return Task.CompletedTask;
            SelectKey = Selected!.Record.Key;
            return _main.OpenRules(r, this);
        }

        [RelayCommand]
        private void ReportSign()
        {
            if (Selected != null) _main.Reporter.Report(Selected.Record, t => _main.ShowToast(t));
        }

        [RelayCommand]
        private Task Practice() => _main.Navigate<SignQuizViewModel>(vm => vm.Configure(SignQuizStart.Practice));

        public override bool HandleKey(Key key, ModifierKeys modifiers)
        {
            if (Items.Count == 0) return false;
            int i = Selected == null ? -1 : Items.IndexOf(Selected);
            if (key == Key.Down || key == Key.J)
            {
                Selected = Items[Math.Min(Items.Count - 1, i + 1)];
                return true;
            }
            if (key == Key.Up || key == Key.K)
            {
                Selected = Items[Math.Max(0, i - 1)];
                return true;
            }
            return false;
        }
    }
}
