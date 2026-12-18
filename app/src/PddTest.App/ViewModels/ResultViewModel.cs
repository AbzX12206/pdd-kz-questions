using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Common;
using PddTest.Core.Sessions;

namespace PddTest.App.ViewModels
{
    public sealed class TopicResultRow
    {
        public string Name { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Score { get; set; } = "";
        public double Percent { get; set; }
    }

    public sealed class MistakeRow
    {
        public int Index { get; set; }
        public int Number { get; set; }
        public string Question { get; set; } = "";
        public string YourAnswer { get; set; } = "";
        public string CorrectAnswer { get; set; } = "";
    }

    public sealed partial class ResultViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private QuizSession? _session;
        private QuizResult? _result;

        [ObservableProperty] private string _title = "";
        [ObservableProperty] private string _percentText = "";
        [ObservableProperty] private string _scoreText = "";
        [ObservableProperty] private string _verdictText = "";
        [ObservableProperty] private bool _passed;
        [ObservableProperty] private bool _isExam;
        [ObservableProperty] private string _durationText = "";
        [ObservableProperty] private string _thresholdText = "";

        public ResultViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
        }

        public override Section Section => IsExam ? Section.Exam : Section.Practice;

        public List<TopicResultRow> Topics { get; } = new List<TopicResultRow>();
        public List<MistakeRow> Mistakes { get; } = new List<MistakeRow>();
        public bool HasMistakes => Mistakes.Count > 0;

        public void Load(QuizSession session, QuizResult result)
        {
            _session = session;
            _result = result;
            IsExam = session.IsExam;
            Title = IsExam ? Loc.Get("S.Result.ExamTitle") : Loc.Format("S.Result.SessionTitle", _state.ModeTitle(session.Mode));
            PercentText = Loc.Percent(result.Percent);
            ScoreText = Loc.Format("S.Result.Score", result.Correct, result.Total);
            Passed = result.Passed;
            VerdictText = IsExam ? Loc.Get(result.Passed ? "S.Result.Passed" : "S.Result.Failed") : Loc.Format("S.Result.Answered", result.Total - result.Unanswered, result.Total);
            DurationText = Loc.Format("S.Result.Time", Loc.Duration(result.Duration));
            ThresholdText = Loc.Format("S.Result.Threshold", Loc.Percent(result.PassPercent));

            Topics.Clear();
            Topics.AddRange(result.ByTopic.Select(t => new TopicResultRow
            {
                Name = _state.TopicShortName(t.Topic),
                FullName = _state.TopicName(t.Topic),
                Score = t.Correct + " / " + t.Total,
                Percent = t.Percent,
            }));

            Mistakes.Clear();
            foreach (var i in result.MistakeIndexes)
            {
                var it = session.Items[i];
                Mistakes.Add(new MistakeRow
                {
                    Index = i,
                    Number = i + 1,
                    Question = it.Question.Text,
                    YourAnswer = it.SelectedOriginal.HasValue ? it.Question.Options[it.SelectedOriginal.Value] : Loc.Get("S.Quiz.NotAnswered"),
                    CorrectAnswer = it.Question.Options[it.Question.Correct],
                });
            }
            OnPropertyChanged(nameof(HasMistakes));
            OnPropertyChanged(nameof(Section));
        }

        [RelayCommand]
        private Task ReviewMistakes() => Review(_result?.MistakeIndexes ?? new List<int>());

        [RelayCommand]
        private Task ReviewOne(MistakeRow? row) => row == null ? Task.CompletedTask : Review(new[] { row.Index }.Concat(_result!.MistakeIndexes.Where(i => i != row.Index)).ToList());

        private async Task Review(IReadOnlyList<int> indexes)
        {
            if (_session == null || indexes.Count == 0) return;
            var review = QuizSession.ReviewOf(_session, indexes, SystemClock.Instance);
            await _main.StartQuiz(review);
        }

        [RelayCommand]
        private async Task Again()
        {
            if (IsExam) await _main.Navigate<ExamStartViewModel>();
            else await _main.NavigateSection(Section.Practice);
        }

        [RelayCommand]
        private Task Home() => _main.NavigateSection(Section.Home);
    }
}
