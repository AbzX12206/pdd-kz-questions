using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Questions;
using PddTest.Core.Sessions;

namespace PddTest.App.ViewModels
{
    public sealed class QuestionRow
    {
        public QuestionRow(Question q, string topicName, string note = "")
        {
            Question = q;
            TopicName = topicName;
            Note = note;
        }

        public Question Question { get; }
        public string Text => Question.Text;
        public string TopicName { get; }
        public string Note { get; }
        public bool HasNote => Note.Length > 0;
        public string RuleRef => RuleRefFormat.Display(Question.RuleRef);
        public string Signs => Question.SignCodes.Count == 0 ? "" : Loc.Format("S.Row.Signs", string.Join(", ", Question.SignCodes));
        public bool NeedsReview => !Question.IsOk;
    }

    public sealed partial class FavoritesViewModel : PageViewModel
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;

        [ObservableProperty] private bool _isEmptyList;

        public FavoritesViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
        }

        public override Section Section => Section.Favorites;

        public ObservableCollection<QuestionRow> Items { get; } = new ObservableCollection<QuestionRow>();

        public override async Task OnNavigatedTo()
        {
            var data = await Task.Run(() => (_state.Store.GetFavorites(), _state.Store.GetAllNotes().ToDictionary(n => n.QuestionId, n => n.Text)));
            Items.Clear();
            foreach (var id in data.Item1)
            {
                var q = _state.Bank.Find(id);
                if (q == null) continue; // kept in storage, hidden while the base does not have it
                Items.Add(new QuestionRow(q, _state.TopicShortName(q.Topic), data.Item2.TryGetValue(id, out var n) ? n : ""));
            }
            IsEmptyList = Items.Count == 0;
        }

        [RelayCommand]
        private async Task StartAll()
        {
            if (Items.Count == 0) return;
            await _main.StartQuiz(_state.Study.CreateFavorites());
        }

        [RelayCommand]
        private async Task Open(QuestionRow? row)
        {
            if (row == null) return;
            var list = Items.Select(i => i.Question).ToList();
            await _main.StartQuiz(_state.Study.CreateFromQuestions(QuizMode.Favorites, list, list.IndexOf(row.Question)));
        }

        [RelayCommand]
        private void Remove(QuestionRow? row)
        {
            if (row == null) return;
            _state.Store.SetFavorite(row.Question.Id, false);
            Items.Remove(row);
            IsEmptyList = Items.Count == 0;
            _main.ShowToast(Loc.Get("S.Fav.Removed"), () =>
            {
                _state.Store.SetFavorite(row.Question.Id, true);
                _ = OnNavigatedTo();
            });
        }
    }
}
