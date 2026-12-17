using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PddTest.App.ViewModels;

namespace PddTest.App.Views
{
    public partial class QuizView : UserControl
    {
        private const double WideLayout = 1180;
        private Point _dragStart;
        private MediaViewModel? _dragItem;

        public QuizView()
        {
            InitializeComponent();
            DataContextChanged += (_, __) => FocusQuestion();
        }

        private QuizViewModel? Vm => DataContext as QuizViewModel;

        private void FocusQuestion()
        {
            // Keyboard focus on the page so 1–6 / arrows work immediately, without stealing it from text boxes.
            Dispatcher.BeginInvoke(new System.Action(() =>
            {
                if (!(Keyboard.FocusedElement is TextBox)) Focus();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        /// <summary>Wide window: media beside the question. Narrow: media between question and options.</summary>
        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool wide = ActualWidth - (Navigator.IsVisible ? Navigator.ActualWidth : 0) >= WideLayout;
            if (wide)
            {
                MediaColumn.Width = new GridLength(0.9, GridUnitType.Star);
                Grid.SetColumn(MediaPanel, 1);
                Grid.SetRow(MediaPanel, 0);
                Grid.SetRowSpan(MediaPanel, 3);
                MediaPanel.Margin = new Thickness(24, 0, 0, 16);
            }
            else
            {
                MediaColumn.Width = new GridLength(0);
                Grid.SetColumn(MediaPanel, 0);
                Grid.SetRow(MediaPanel, 1);
                Grid.SetRowSpan(MediaPanel, 1);
                MediaPanel.Margin = new Thickness(0, 0, 0, 16);
            }
        }

        private void OnCaptionLostFocus(object sender, RoutedEventArgs e)
        {
            var vm = Vm;
            if (vm?.SelectedMedia != null) vm.SaveCaptionCommand.Execute(vm.SelectedMedia);
        }

        // ----- drag to reorder thumbnails -----

        private void OnThumbMouseDown(object sender, MouseButtonEventArgs e)
        {
            _dragStart = e.GetPosition(Thumbs);
            _dragItem = ItemUnder(e.OriginalSource as DependencyObject);
        }

        private void OnThumbMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragItem == null || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(Thumbs);
            if (System.Math.Abs(p.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                System.Math.Abs(p.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            var item = _dragItem;
            _dragItem = null;
            DragDrop.DoDragDrop(Thumbs, new DataObject(typeof(MediaViewModel), item), DragDropEffects.Move);
        }

        private void OnThumbDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(typeof(MediaViewModel)))
            {
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
        }

        private void OnThumbDrop(object sender, DragEventArgs e)
        {
            if (!(e.Data.GetData(typeof(MediaViewModel)) is MediaViewModel item) || Vm == null) return;
            e.Handled = true;
            var target = ItemUnder(e.OriginalSource as DependencyObject);
            int index = target == null ? Vm.Media.Count - 1 : Vm.Media.IndexOf(target);
            if (index >= 0) Vm.MoveMediaTo(item, index);
        }

        private static MediaViewModel? ItemUnder(DependencyObject? d)
        {
            while (d != null && !(d is ListBoxItem)) d = VisualTreeHelper.GetParent(d);
            return (d as ListBoxItem)?.DataContext as MediaViewModel;
        }
    }
}
