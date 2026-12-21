using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;

namespace PddTest.App.ViewModels
{
    public sealed partial class ExamStartViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private readonly DialogService _dialogs;

        [ObservableProperty] private string _rulesText = "";
        [ObservableProperty] private string _poolText = "";
        [ObservableProperty] private string _excludedText = "";
        [ObservableProperty] private bool _hasActiveExam;
        [ObservableProperty] private bool _canStart;
        [ObservableProperty] private string _questionsValue = "";
        [ObservableProperty] private string _minutesValue = "";
        [ObservableProperty] private string _thresholdValue = "";

        public ExamStartViewModel(AppState state, MainViewModel main, DialogService dialogs)
        {
            _state = state;
            _main = main;
            _dialogs = dialogs;
        }

        public override Section Section => Section.Exam;

        public override async Task OnNavigatedTo()
        {
            var s = _state.Settings;
            var pool = await Task.Run(() => _state.Study.ExamPool(_state.QuestionsWithPicture).Count);
            HasActiveExam = await Task.Run(() => _state.Study.HasActiveExam());
            int count = System.Math.Min(s.ExamQuestionCount, pool);
            QuestionsValue = count.ToString();
            MinutesValue = s.ExamMinutes.ToString();
            ThresholdValue = Loc.Percent(s.PassPercent);
            PoolText = Loc.Format("S.ExamStart.Pool", pool);
            int excluded = 0;
            foreach (var q in _state.Bank.OkQuestions)
                if (q.NeedsImage && !_state.QuestionsWithPicture.Contains(q.Id)) excluded++;
            ExcludedText = s.ExamIncludeWithoutImage || excluded == 0 ? "" : Loc.Format("S.ExamStart.Excluded", excluded);
            CanStart = pool > 0;
        }

        [RelayCommand]
        private async Task Start()
        {
            if (HasActiveExam)
            {
                if (!_dialogs.Confirm(Loc.Get("S.ExamStart.NewTitle"), Loc.Get("S.ExamStart.NewText"), Loc.Get("S.ExamStart.NewConfirm"), danger: true)) return;
                var old = _state.Study.RestoreActiveExam();
                if (old != null) _state.Study.AbandonExam(old);
            }
            var session = await Task.Run(() => _state.Study.CreateExam(_state.QuestionsWithPicture));
            await _main.StartQuiz(session);
        }

        [RelayCommand]
        private async Task Continue()
        {
            var s = _state.Study.RestoreActiveExam();
            if (s != null) await _main.StartQuiz(s);
        }
    }
}
