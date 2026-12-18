using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PddTest.App.ViewModels;

namespace PddTest.App.Views
{
    public partial class QuestionEditorView : UserControl
    {
        private const string DragFormat = "PddTest.OptionRow";
        private Point _dragStart;
        private OptionEditRow? _dragRow;

        public QuestionEditorView()
        {
            InitializeComponent();
            Loaded += (_, __) => QuestionText.Focus();
        }

        private QuestionEditorViewModel? Vm => DataContext as QuestionEditorViewModel;

        /// <summary>Ctrl+Z / Ctrl+Y act on the whole form (the text boxes' own undo is off), Ctrl+S saves.</summary>
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (Vm != null && Vm.HandleFormKey(key, Keyboard.Modifiers)) e.Handled = true;
        }

        // ---- drag and drop of options ----

        private void OnHandleDown(object sender, MouseButtonEventArgs e)
        {
            _dragStart = e.GetPosition(this);
            _dragRow = (sender as FrameworkElement)?.DataContext as OptionEditRow;
        }

        private void OnHandleMove(object sender, MouseEventArgs e)
        {
            if (_dragRow == null || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(this);
            if (System.Math.Abs(p.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance
                && System.Math.Abs(p.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            var row = _dragRow;
            _dragRow = null;
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(DragFormat, row), DragDropEffects.Move);
        }

        private void OnOptionDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DragFormat) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnOptionDrop(object sender, DragEventArgs e)
        {
            if (Vm == null || !(e.Data.GetData(DragFormat) is OptionEditRow row)) return;
            var target = RowAt(e.OriginalSource as DependencyObject);
            int from = Vm.Options.IndexOf(row);
            int to = target != null ? Vm.Options.IndexOf(target) : Vm.Options.Count - 1;
            Vm.MoveOption(from, to);
            e.Handled = true;
        }

        private static OptionEditRow? RowAt(DependencyObject? d)
        {
            while (d != null)
            {
                if (d is FrameworkElement fe && fe.DataContext is OptionEditRow r) return r;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }
    }
}
