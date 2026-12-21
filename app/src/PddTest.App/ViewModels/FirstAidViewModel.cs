using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Questions;

namespace PddTest.App.ViewModels
{
    /// <summary>
    /// «Алғашқы көмек»: the screen of the first aid topic. Shows that it is study material and does not replace medical
    /// help, the emergency numbers and the sources, and starts practice on the topic.
    /// </summary>
    public sealed partial class FirstAidViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;

        [ObservableProperty] private string _title = "";
        [ObservableProperty] private string _countText = "";
        [ObservableProperty] private bool _canStart;

        public FirstAidViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
        }

        public override Section Section => Section.FirstAid;

        public override Task OnNavigatedTo()
        {
            int n = _state.Bank.OkQuestions.Count(q => q.Topic == FirstAid.Topic);
            Title = _state.TopicName(FirstAid.Topic);
            CountText = Loc.Format("S.FirstAid.Count", n);
            CanStart = n > 0;
            return Task.CompletedTask;
        }

        [RelayCommand]
        private async Task Start()
        {
            if (!CanStart) return;
            await _main.StartQuiz(_state.Study.CreatePractice(new[] { FirstAid.Topic }, new[] { 1, 2, 3 }));
        }
    }
}
