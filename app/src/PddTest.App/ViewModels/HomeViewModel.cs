using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Stats;

namespace PddTest.App.ViewModels
{
    public sealed class TopicRow
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>Full official name (tooltip); Name is the short one.</summary>
        public string FullName { get; set; } = "";
        public int Total { get; set; }
        public int Seen { get; set; }
        public double Coverage { get; set; }
        public double Accuracy { get; set; }
        public string CountText { get; set; } = "";
        public string AccuracyText { get; set; } = "";
        public string AutomationName => FullName + ", " + CountText + ", " + AccuracyText;
    }

    public sealed partial class HomeViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;

        [ObservableProperty] private bool _hasActiveExam;
        [ObservableProperty] private string _accuracyText = "—";
        [ObservableProperty] private string _seenText = "";
        [ObservableProperty] private int _dueErrors;
        [ObservableProperty] private string _dueText = "";
        [ObservableProperty] private string _readinessText = "";
        [ObservableProperty] private string _readinessHint = "";
        [ObservableProperty] private string _marathonText = "";
        [ObservableProperty] private string _streakText = "";
        [ObservableProperty] private bool _isFirstRun;
        [ObservableProperty] private List<TopicRow> _topics = new List<TopicRow>();
        [ObservableProperty] private string _baseInfo = "";

        public HomeViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
        }

        public override Section Section => Section.Home;

        public override async Task OnNavigatedTo()
        {
            IsBusy = true;
            var bank = _state.Bank;
            var data = await Task.Run(() => (
                summary: StatsService.Build(bank, _state.Store.GetAnswers(), _state.Store.GetAllStates(),
                    _state.Store.GetFinishedAttempts("exam"), _state.Settings.PassPercent, DateTime.Today),
                active: _state.Study.HasActiveExam(),
                marathon: _state.Study.GetMarathonState()));
            var s = data.summary;
            HasActiveExam = data.active;
            IsFirstRun = s.TotalAnswers == 0;
            AccuracyText = s.TotalAnswers == 0 ? "—" : Loc.Percent(s.Accuracy);
            SeenText = Loc.Format("S.Home.Seen", s.QuestionsSeen, s.QuestionsTotal);
            DueErrors = s.ReviewDue;
            DueText = s.ReviewDue == 0 ? Loc.Get("S.Home.NoDue") : Loc.Format("S.Home.Due", s.ReviewDue);
            ReadinessText = Loc.Get("S.Readiness." + s.Readiness);
            ReadinessHint = s.Readiness != Readiness.NotEnoughData && s.RecentExamAverage.HasValue ? Loc.Format("S.Readiness.Avg", Loc.Percent(s.RecentExamAverage.Value)) : Loc.Get("S.Readiness.Hint");
            StreakText = Loc.Format("S.Home.Streak", s.StreakDays);
            int total = bank.OkQuestions.Count;
            MarathonText = data.marathon == null || data.marathon.Order.Count == 0
                ? Loc.Format("S.Home.MarathonNew", total)
                : Loc.Format("S.Home.MarathonContinue", Math.Min(data.marathon.Position + 1, total), total);
            BaseInfo = Loc.Format("S.Home.BaseInfo", total, bank.PddEdition);
            Topics = s.Topics.Where(t => t.Questions > 0).Select(t => new TopicRow
            {
                Key = t.Topic,
                Name = _state.TopicShortName(t.Topic),
                FullName = _state.TopicName(t.Topic),
                Total = t.Questions,
                Seen = t.Seen,
                Coverage = t.Coverage,
                Accuracy = t.Accuracy,
                CountText = Loc.Format("S.Home.TopicCount", t.Seen, t.Questions),
                AccuracyText = t.Answers == 0 ? Loc.Get("S.Home.TopicNotStarted") : Loc.Format("S.Home.TopicAccuracy", Loc.Percent(t.Accuracy)),
            }).ToList();
            IsBusy = false;
        }

        [RelayCommand]
        private Task StartExam() => _main.NavigateSection(Section.Exam);

        [RelayCommand]
        private async Task ContinueExam()
        {
            var s = _state.Study.RestoreActiveExam();
            if (s != null) await _main.StartQuiz(s);
        }

        [RelayCommand]
        private Task Practice() => _main.NavigateSection(Section.Practice);

        [RelayCommand]
        private async Task Errors()
        {
            if (DueErrors == 0) await _main.NavigateSection(Section.Errors);
            else await _main.StartQuiz(_state.Study.CreateErrors());
        }

        [RelayCommand]
        private async Task Marathon() => await _main.StartQuiz(_state.Study.CreateMarathon(false));

        [RelayCommand]
        private async Task OpenTopic(TopicRow? row)
        {
            if (row == null) return;
            await _main.StartQuiz(_state.Study.CreatePractice(new[] { row.Key }, Array.Empty<int>()));
        }
    }
}
