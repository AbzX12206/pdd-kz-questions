using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Srs;

namespace PddTest.App.ViewModels
{
    public sealed class BoxRow
    {
        public string Label { get; set; } = "";
        public string Interval { get; set; } = "";
        public int Count { get; set; }
        public double Percent { get; set; }
    }

    public sealed partial class ErrorsViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;

        [ObservableProperty] private int _due;
        [ObservableProperty] private int _inReview;
        [ObservableProperty] private string _dueText = "";
        [ObservableProperty] private List<BoxRow> _boxes = new List<BoxRow>();
        [ObservableProperty] private int _signsDue;
        [ObservableProperty] private string _signsDueText = "";

        public ErrorsViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
        }

        public override Section Section => Section.Errors;

        public override async Task OnNavigatedTo()
        {
            var states = await Task.Run(() => _state.Store.GetAllStates().Where(s => _state.Bank.Find(s.QuestionId)?.IsOk == true).ToList());
            Due = Leitner.Due(states, DateTime.Today).Count;
            var counts = Leitner.CountByBox(states);
            InReview = counts.Sum();
            DueText = Due == 0 ? Loc.Get("S.Errors.NoneDue") : Loc.Format("S.Errors.DueCount", Due);
            int max = Math.Max(1, counts.Max());
            SignsDue = await Task.Run(() => _state.SignStudy.DueItems().Count);
            SignsDueText = SignsDue == 0 ? Loc.Get("S.Errors.SignsNone") : Loc.Format("S.Errors.SignsDue", SignsDue);
            Boxes = Enumerable.Range(0, Leitner.Boxes).Select(i => new BoxRow
            {
                Label = Loc.Format("S.Errors.Box", i + 1),
                Interval = i == 0 ? Loc.Get("S.Errors.Today") : Loc.Format("S.Errors.Days", Leitner.IntervalDays[i]),
                Count = counts[i],
                Percent = 100.0 * counts[i] / max,
            }).ToList();
        }

        [RelayCommand]
        private async Task Start()
        {
            if (Due == 0) return;
            await _main.StartQuiz(_state.Study.CreateErrors());
        }

        [RelayCommand]
        private Task StartSigns() => _main.Navigate<SignQuizViewModel>(vm => vm.Configure(SignQuizStart.Errors));

        [RelayCommand]
        private Task Practice() => _main.NavigateSection(Section.Practice);
    }
}
