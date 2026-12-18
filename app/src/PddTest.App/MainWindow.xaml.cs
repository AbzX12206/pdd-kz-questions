using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using PddTest.App.Controls;
using PddTest.App.Services;
using PddTest.App.ViewModels;

namespace PddTest.App
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _vm;
        private readonly ThemeService _theme;
        private WindowState _stateBeforeFull;
        private WindowStyle _styleBeforeFull;
        private bool _fullScreen;

        public MainWindow(MainViewModel vm, ThemeService theme)
        {
            InitializeComponent();
            _vm = vm;
            _theme = theme;
            DataContext = vm;
            vm.PropertyChanged += OnVmChanged;
            UpdateNavWidth();
        }

        private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.NavCollapsed)) UpdateNavWidth();
        }

        /// <summary>Collapsed: icons only. Expanded: at least Nav.Width, wider when large text needs it.</summary>
        private void UpdateNavWidth()
        {
            if (_vm.NavCollapsed)
            {
                NavBar.MinWidth = 0;
                NavBar.Width = (double)FindResource("Nav.WidthCollapsed");
            }
            else
            {
                NavBar.Width = double.NaN;
                NavBar.MinWidth = (double)FindResource("Nav.Width");
            }
        }

        private void OnPageChanged(object? sender, System.Windows.Data.DataTransferEventArgs e)
        {
            // Short fade (120 ms) unless animations are off (setting, low-end mode or Windows setting).
            if (!_theme.AnimationsEnabled)
            {
                PageHost.BeginAnimation(OpacityProperty, null);
                PageHost.Opacity = 1;
                return;
            }
            PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(120)));
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.F11)
            {
                ToggleFullScreen();
                e.Handled = true;
                return;
            }

            var focused = Keyboard.FocusedElement as DependencyObject;
            bool inText = focused is TextBox || focused is PasswordBox || focused is ComboBox || (focused is ComboBoxItem);

            if (key == Key.Space && !inText && !(focused is ButtonBase) && !(focused is Slider) && VideoPlayer.Active != null && VideoPlayer.Active.IsVisible)
            {
                VideoPlayer.Active.TogglePlay();
                e.Handled = true;
                return;
            }

            // Arrow keys move inside sliders and lists; leave them alone there.
            if ((key == Key.Left || key == Key.Right) && (focused is Slider || focused is ListBoxItem)) return;

            if (_vm.HandleKey(key, Keyboard.Modifiers, inText))
                e.Handled = true;
            else if (key == Key.Escape && _fullScreen)
            {
                ToggleFullScreen();
                e.Handled = true;
            }
        }

        private void ToggleFullScreen()
        {
            if (!_fullScreen)
            {
                _stateBeforeFull = WindowState;
                _styleBeforeFull = WindowStyle;
                WindowStyle = WindowStyle.None;
                WindowState = WindowState.Normal; // re-maximise so the taskbar is covered
                WindowState = WindowState.Maximized;
                _fullScreen = true;
            }
            else
            {
                WindowStyle = _styleBeforeFull;
                WindowState = _stateBeforeFull;
                _fullScreen = false;
            }
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private async void OnDrop(object sender, DragEventArgs e)
        {
            if (!(e.Data.GetData(DataFormats.FileDrop) is string[] files) || files.Length == 0) return;
            if (e.Handled) return; // handled by a control (e.g. reordering thumbnails)
            e.Handled = true;
            try
            {
                await _vm.HandleDrop(files);
            }
            catch (Exception ex)
            {
                _vm.State.Log.Error("Drop failed", ex);
                _vm.Dialogs.Error(Loc.Get("S.Media.ImportProblems"), ex);
            }
        }

        private void OnViewerWheel(object sender, MouseWheelEventArgs e)
        {
            double f = e.Delta > 0 ? 1.15 : 1 / 1.15;
            double s = Math.Max(0.2, Math.Min(8, ViewerScale.ScaleX * f));
            ViewerScale.ScaleX = s;
            ViewerScale.ScaleY = s;
            e.Handled = true;
        }

        private void OnViewerVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (ImageViewer.IsVisible)
            {
                ViewerScale.ScaleX = ViewerScale.ScaleY = 1;
                Dispatcher.BeginInvoke(new Action(() => ViewerScroll.Focus()));
                // Fit large images to the window at first.
                if (ViewerImage.Source is System.Windows.Media.Imaging.BitmapSource b && b.Width > 0)
                {
                    double fit = Math.Min(ActualWidth * 0.95 / b.Width, ActualHeight * 0.95 / b.Height);
                    if (fit < 1) ViewerScale.ScaleX = ViewerScale.ScaleY = fit;
                }
            }
        }
    }
}
