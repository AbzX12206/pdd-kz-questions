using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Sessions;

namespace PddTest.App.ViewModels
{
    public sealed class TopicFilter
    {
        public TopicFilter(string? key, string name)
        {
            Key = key;
            Name = name;
        }

        public string? Key { get; }
        public string Name { get; }
        public override string ToString() => Name;
    }

    public sealed partial class SearchViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private readonly DispatcherTimer _debounce;
        private CancellationTokenSource? _cts;

        [ObservableProperty] private string _query = "";
        [ObservableProperty] private TopicFilter? _topic;
        [ObservableProperty] private string _resultText = "";
        [ObservableProperty] private bool _noResults;
        [ObservableProperty] private bool _isIdle = true;

        public SearchViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
            _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _debounce.Tick += (_, __) => { _debounce.Stop(); _ = Run(); };
        }

        public override Section Section => Section.Search;

        public List<TopicFilter> TopicFilters { get; } = new List<TopicFilter>();
        public ObservableCollection<QuestionRow> Results { get; } = new ObservableCollection<QuestionRow>();

        /// <summary>The view moves keyboard focus into the search box when this is raised.</summary>
        public event EventHandler? FocusRequested;

        public override Task OnNavigatedTo()
        {
            if (TopicFilters.Count == 0)
            {
                TopicFilters.Add(new TopicFilter(null, Loc.Get("S.Search.AllTopics")));
                TopicFilters.AddRange(_state.Bank.Topics.Select(t => new TopicFilter(t, _state.TopicShortName(t))));
                OnPropertyChanged(nameof(TopicFilters));
                Topic = TopicFilters[0];
            }
            FocusRequested?.Invoke(this, EventArgs.Empty);
            return Task.CompletedTask;
        }

        partial void OnQueryChanged(string value) => Restart();
        partial void OnTopicChanged(TopicFilter? value) => Restart();

        private void Restart()
        {
            _debounce.Stop();
            _debounce.Start();
        }

        private async Task Run()
        {
            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            var q = Query;
            var topic = Topic?.Key;
            IsIdle = string.IsNullOrWhiteSpace(q) && topic == null;
            if (IsIdle)
            {
                Results.Clear();
                NoResults = false;
                ResultText = "";
                return;
            }
            var found = await Task.Run(() => _state.Search.Search(q, topic));
            if (cts.IsCancellationRequested) return;
            Results.Clear();
            foreach (var x in found) Results.Add(new QuestionRow(x, _state.TopicShortName(x.Topic)));
            NoResults = Results.Count == 0;
            ResultText = Loc.Format("S.Search.Found", Results.Count);
        }

        [RelayCommand]
        private async Task Open(QuestionRow? row)
        {
            if (row == null) return;
            var list = Results.Select(r => r.Question).ToList();
            await _main.StartQuiz(_state.Study.CreateFromQuestions(QuizMode.Search, list, list.IndexOf(row.Question)));
        }
    }
}
