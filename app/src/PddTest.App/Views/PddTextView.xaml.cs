using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PddTest.App.ViewModels;

namespace PddTest.App.Views
{
    public partial class PddTextView : UserControl
    {
        private PddTextViewModel? _vm;
        private ScrollViewer? _scroll;
        private bool _scrolling;

        public PddTextView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
            Loaded += OnLoaded;
            Unloaded += (s, e) => Attach(null);
        }

        // The same view can be reused for a new page (WPF keeps it when the template does not change), and the
        // page may ask to scroll before the view is attached to it: on attach the view scrolls to the page's position.
        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsLoaded) Attach(DataContext as PddTextViewModel);
        }

        private void OnLoaded(object sender, RoutedEventArgs e) => Attach(DataContext as PddTextViewModel);

        private void Attach(PddTextViewModel? vm)
        {
            if (ReferenceEquals(vm, _vm)) return;
            if (_vm != null) _vm.ScrollRequested -= OnScrollRequested;
            _vm = vm;
            if (_vm == null) return;
            _vm.ScrollRequested += OnScrollRequested;
            var page = _vm;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (ReferenceEquals(page, _vm)) ScrollTo(page.TopBlock);
            }));
        }

        private void OnScrollRequested(int block) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => ScrollTo(block)));

        private ScrollViewer? Scroll()
        {
            if (_scroll != null) return _scroll;
            TextList.ApplyTemplate();
            _scroll = TextList.Template?.FindName("PART_Scroll", TextList) as ScrollViewer;
            if (_scroll != null) _scroll.ScrollChanged += OnScrollChanged;
            return _scroll;
        }

        /// <summary>With item scrolling the vertical offset is the index of the first visible block.</summary>
        private void ScrollTo(int block)
        {
            var sv = Scroll();
            if (sv == null) return;
            _scrolling = true;
            try
            {
                sv.ScrollToVerticalOffset(block);
            }
            finally
            {
                _scrolling = false;
            }
        }

        private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_scrolling || _vm == null || e.VerticalChange == 0) return;
            _vm.SetTop((int)Math.Round(e.VerticalOffset));
        }

        private void TocList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TocList.SelectedItem != null) TocList.ScrollIntoView(TocList.SelectedItem);
        }

        private void GoToBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || _vm == null) return;
            _vm.GoToCommand.Execute(null);
            e.Handled = true;
        }

        /// <summary>Enter: next match, Shift+Enter: previous one.</summary>
        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || _vm == null) return;
            // The text box updates the query with a delay: apply it first.
            SearchBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            if (Keyboard.Modifiers == ModifierKeys.Shift) _vm.PreviousHitCommand.Execute(null);
            else _vm.NextHitCommand.Execute(null);
            e.Handled = true;
        }
    }
}
