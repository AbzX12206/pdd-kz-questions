using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PddTest.App.ViewModels;

namespace PddTest.App.Views
{
    public partial class EditorListView : UserControl
    {
        public EditorListView()
        {
            InitializeComponent();
        }

        private EditorListViewModel? Vm => DataContext as EditorListViewModel;

        private void OnOpen(object sender, MouseButtonEventArgs e)
        {
            if (RowsList.SelectedItem is EditorRow row) Vm?.OpenCommand.Execute(row);
        }

        private void OnListKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && RowsList.SelectedItem is EditorRow row)
            {
                Vm?.OpenCommand.Execute(row);
                e.Handled = true;
            }
        }
    }
}
