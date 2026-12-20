using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using PddTest.App.Services;
using PddTest.Core.Stats;

namespace PddTest.App.ViewModels
{
    public sealed class ExamRow
    {
        public string Date { get; set; } = "";
        public string Score { get; set; } = "";
        public string Percent { get; set; } = "";
        public bool Passed { get; set; }
        public string Verdict { get; set; } = "";
        public string Duration { get; set; } = "";
    }

    public sealed partial class StatsViewModel : PageViewModel
    {
        private readonly AppState _state;

        [ObservableProperty] private string _accuracyText = "—";
        [ObservableProperty] private string _answersText = "0";
        [ObservableProperty] private string _seenText = "";
        [ObservableProperty] private string _readinessText = "";
        [ObservableProperty] private string _readinessHint = "";
        [ObservableProperty] private string _streakText = "";
        [ObservableProperty] private IReadOnlyList<DayPoint>? _days;
        [ObservableProperty] private List<TopicRow> _topics = new List<TopicRow>();
        [ObservableProperty] private List<TopicRow> _weak = new List<TopicRow>();
        [ObservableProperty] private List<ExamRow> _exams = new List<ExamRow>();
        [ObservableProperty] private bool _isEmptyStats;
        [ObservableProperty] private string _signsText = "";

        public StatsViewModel(AppState state)
        {
            _state = state;
        }

        public override Section Section => Section.Stats;

        public override async Task OnNavigatedTo()
        {
            IsBusy = true;
            var bank = _state.Bank;
            var s = await Task.Run(() => StatsService.Build(bank, _state.Store.GetAnswers(), _state.Store.GetAllStates(),
                _state.Store.GetFinishedAttempts("exam"), _state.Settings.PassPercent, DateTime.Today));
            IsEmptyStats = s.TotalAnswers == 0;
            AccuracyText = s.TotalAnswers == 0 ? "—" : Loc.Percent(s.Accuracy);
            AnswersText = s.TotalAnswers.ToString();
            SeenText = Loc.Format("S.Home.Seen", s.QuestionsSeen, s.QuestionsTotal);
            ReadinessText = Loc.Get("S.Readiness." + s.Readiness);
            ReadinessHint = s.Readiness != Readiness.NotEnoughData && s.RecentExamAverage.HasValue ? Loc.Format("S.Readiness.Avg", Loc.Percent(s.RecentExamAverage.Value)) : Loc.Get("S.Readiness.Hint");
            StreakText = Loc.Format("S.Home.Streak", s.StreakDays);
            Days = s.Days;
            Topics = s.Topics.Where(t => t.Questions > 0).OrderBy(t => t.Answers == 0 ? 1 : 0).ThenBy(t => t.Accuracy).Select(Row).ToList();
            Weak = s.WeakTopics.Select(Row).ToList();
            Exams = s.Exams.Take(30).Select(e => new ExamRow
            {
                Date = e.FinishedAtUtc.HasValue ? Loc.Date(e.FinishedAtUtc.Value.ToLocalTime()) : "",
                Score = e.Correct + " / " + e.Total,
                Percent = Loc.Percent(e.Percent ?? 0),
                Passed = e.Passed == true,
                Verdict = Loc.Get(e.Passed == true ? "S.Result.PassedShort" : "S.Result.FailedShort"),
                Duration = Loc.Duration(TimeSpan.FromSeconds(e.DurationSeconds ?? 0)),
            }).ToList();
            var ss = await Task.Run(() => _state.SignStudy.Stats());
            SignsText = ss.Answers == 0 ? Loc.Get("S.Stats.SignsNone") : Loc.Format("S.Stats.SignsText", ss.Answers, Loc.Percent(ss.Accuracy), ss.InReview);
            IsBusy = false;
        }

        private TopicRow Row(TopicProgress t) => new TopicRow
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
        };
    }
}
