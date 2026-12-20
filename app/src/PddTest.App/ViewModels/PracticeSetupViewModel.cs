using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;

namespace PddTest.App.ViewModels
{
    public sealed partial class TopicChoice : ObservableObject
    {
        [ObservableProperty] private bool _isSelected;

        public TopicChoice(string key, string name, int count, Action changed)
        {
            Key = key;
            Name = name;
            Count = count;
            PropertyChanged += (_, e) => { if (e.PropertyName == nameof(IsSelected)) changed(); };
        }

        public string Key { get; }
        public string FullName { get; set; } = "";
        public string Name { get; }
        public int Count { get; }
    }

    public sealed partial class PracticeSetupViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;

        [ObservableProperty] private bool _difficulty1 = true;
        [ObservableProperty] private bool _difficulty2 = true;
        [ObservableProperty] private bool _difficulty3 = true;
        [ObservableProperty] private string _matchText = "";
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanStart))] private int _matchCount;
        public bool CanStart => MatchCount > 0;
        [ObservableProperty] private string _marathonText = "";
        [ObservableProperty] private bool _marathonStarted;
        [ObservableProperty] private string _signQuizText = "";
        [ObservableProperty] private bool _canSignQuiz;

        public PracticeSetupViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
        }

        public override Section Section => Section.Practice;

        public List<TopicChoice> Topics { get; } = new List<TopicChoice>();

        public override Task OnNavigatedTo()
        {
            Topics.Clear();
            foreach (var g in _state.Bank.OkQuestions.GroupBy(q => q.Topic))
                Topics.Add(new TopicChoice(g.Key, _state.TopicShortName(g.Key), g.Count(), UpdateCount) { FullName = _state.TopicName(g.Key) });
            OnPropertyChanged(nameof(Topics));
            var m = _state.Study.GetMarathonState();
            int total = _state.Bank.OkQuestions.Count;
            MarathonStarted = m != null && m.Order.Count > 0;
            MarathonText = MarathonStarted ? Loc.Format("S.Home.MarathonContinue", Math.Min(m!.Position + 1, total), total) : Loc.Format("S.Home.MarathonNew", total);
            int signs = _state.SignStudy.EligibleCount;
            CanSignQuiz = signs > 0;
            SignQuizText = signs > 0 ? Loc.Format("S.Practice.SignQuizText", signs) : Loc.Get("S.Practice.SignQuizNone");
            UpdateCount();
            return Task.CompletedTask;
        }

        [RelayCommand]
        private Task SignQuiz() => _main.Navigate<SignQuizViewModel>(vm => vm.Configure(SignQuizStart.Practice));

        partial void OnDifficulty1Changed(bool value) => UpdateCount();
        partial void OnDifficulty2Changed(bool value) => UpdateCount();
        partial void OnDifficulty3Changed(bool value) => UpdateCount();

        private IEnumerable<string> SelectedTopics => Topics.Where(t => t.IsSelected).Select(t => t.Key);

        private IEnumerable<int> SelectedDifficulties
        {
            get
            {
                if (Difficulty1) yield return 1;
                if (Difficulty2) yield return 2;
                if (Difficulty3) yield return 3;
            }
        }

        private void UpdateCount()
        {
            var topics = new HashSet<string>(SelectedTopics);
            var diffs = new HashSet<int>(SelectedDifficulties);
            MatchCount = diffs.Count == 0 ? 0 : _state.Bank.OkQuestions.Count(q => (topics.Count == 0 || topics.Contains(q.Topic)) && diffs.Contains(q.Difficulty));
            MatchText = topics.Count == 0 ? Loc.Format("S.Practice.MatchAll", MatchCount) : Loc.Format("S.Practice.Match", MatchCount);
        }

        [RelayCommand]
        private void SelectAll(string? all)
        {
            foreach (var t in Topics) t.IsSelected = all == "True";
        }

        [RelayCommand]
        private async Task Start()
        {
            if (MatchCount == 0) return;
            await _main.StartQuiz(_state.Study.CreatePractice(SelectedTopics.ToList(), SelectedDifficulties.ToList()));
        }

        [RelayCommand]
        private async Task Marathon(string? restart)
            => await _main.StartQuiz(_state.Study.CreateMarathon(restart == "True"));
    }
}
