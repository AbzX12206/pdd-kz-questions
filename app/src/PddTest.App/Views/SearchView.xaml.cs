using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PddTest.App.ViewModels;

namespace PddTest.App.Views
{
    public partial class SearchView : UserControl
    {
        private SearchViewModel? _vm;

        public SearchView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
            Loaded += (_, __) => QueryBox.Focus();
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_vm != null) _vm.FocusRequested -= OnFocusRequested;
            _vm = DataContext as SearchViewModel;
            if (_vm != null) _vm.FocusRequested += OnFocusRequested;
        }

        private void OnFocusRequested(object? sender, EventArgs e)
        {
            QueryBox.Focus();
            QueryBox.SelectAll();
        }

        private void OnOpen(object sender, MouseButtonEventArgs e)
        {
            if (ResultsList.SelectedItem is QuestionRow row) _vm?.OpenCommand.Execute(row);
        }

        private void OnListKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && ResultsList.SelectedItem is QuestionRow row)
            {
                _vm?.OpenCommand.Execute(row);
                e.Handled = true;
            }
        }
    }
}
