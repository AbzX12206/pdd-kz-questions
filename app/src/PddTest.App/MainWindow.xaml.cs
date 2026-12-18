using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PddTest.App.Controls;
using PddTest.App.Services;
using PddTest.App.ViewModels;
using PddTest.Core.Common;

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
            DpiChanged += (s, e) => Dispatcher.BeginInvoke(new Action(FitToWorkArea));
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            Closed += (s, e) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        }

        /// <summary>Smallest page area (client area of a 960×600 window); a smaller window scrolls instead of cutting.</summary>
        public const double MinContentWidth = 940;
        public const double MinContentHeight = 560;
        private const double ShellScrollBar = 12; // width of the slim scroll bar (Controls.xaml)

        /// <summary>Screenshot mode sets the client size itself and must not be moved to the CI screen.</summary>
        public bool KeepWindowAsIs { get; set; }

        public IntPtr Handle => new WindowInteropHelper(this).Handle;
        public double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            (PresentationSource.FromVisual(this) as HwndSource)?.AddHook(WndProc);
            FitToWorkArea();
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(FitToWorkArea));

        /// <summary>
        /// Puts the window inside the work area of its monitor (taskbar excluded) at the current Windows scale;
        /// the minimum size shrinks to the work area on small screens (1024×768, 1366×768 at 125–200 %).
        /// </summary>
        public void FitToWorkArea()
        {
            if (KeepWindowAsIs) return;
            var work = WorkArea.WorkAreaDip(Handle, Scale);
            if (work == null) return;
            var current = new DipRect(Left, Top, double.IsNaN(Width) ? ActualWidth : Width, double.IsNaN(Height) ? ActualHeight : Height);
            var fit = WindowFit.Fit(work.Value, current);
            MinWidth = fit.MinWidth;
            MinHeight = fit.MinHeight;
            if (WindowState != WindowState.Normal) return;
            Left = fit.Window.X;
            Top = fit.Window.Y;
            Width = fit.Window.Width;
            Height = fit.Window.Height;
        }

        /// <summary>True when the window lies inside the work area of its monitor; used by the screenshot check.</summary>
        public bool FitsWorkArea(out string info)
        {
            var work = WorkArea.WorkAreaDip(Handle, Scale);
            var win = WorkArea.WindowDip(Handle, Scale);
            info = "work area " + work + ", window " + win + ", scale " + Scale;
            return work != null && win != null && work.Value.Contains(win.Value, 1.0);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WorkArea.WM_GETMINMAXINFO && !KeepWindowAsIs)
            {
                // Never let the window be resized larger than the work area, and never require a minimum larger than it.
                var work = WorkArea.WorkAreaPixels(hwnd);
                if (work != null)
                {
                    var mmi = (WorkArea.MINMAXINFO)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(WorkArea.MINMAXINFO));
                    int ww = work.Value.right - work.Value.left, wh = work.Value.bottom - work.Value.top;
                    mmi.ptMaxTrackSize.x = Math.Min(mmi.ptMaxTrackSize.x <= 0 ? ww : mmi.ptMaxTrackSize.x, ww);
                    mmi.ptMaxTrackSize.y = Math.Min(mmi.ptMaxTrackSize.y <= 0 ? wh : mmi.ptMaxTrackSize.y, wh);
                    mmi.ptMinTrackSize.x = Math.Min(mmi.ptMinTrackSize.x, ww);
                    mmi.ptMinTrackSize.y = Math.Min(mmi.ptMinTrackSize.y, wh);
                    System.Runtime.InteropServices.Marshal.StructureToPtr(mmi, lParam, true);
                }
            }
            else if (msg == WorkArea.WM_EXITSIZEMOVE && !KeepWindowAsIs)
            {
                // Moved to another monitor: take its minimum size (position is left to the user).
                var work = WorkArea.WorkAreaDip(hwnd, Scale);
                if (work != null)
                {
                    MinWidth = Math.Min(WindowFit.MinWindowWidth, work.Value.Width);
                    MinHeight = Math.Min(WindowFit.MinWindowHeight, work.Value.Height);
                }
            }
            return IntPtr.Zero;
        }

        /// <summary>Content fills the client area, but never gets smaller than the minimum: then the shell scrolls.</summary>
        private void OnShellSizeChanged(object sender, SizeChangedEventArgs e)
        {
            double vw = ShellScroll.ActualWidth, vh = ShellScroll.ActualHeight;
            var (w, h) = WindowFit.ContentSize(vw, vh, MinContentWidth, MinContentHeight);
            bool scrollX = !double.IsNaN(w), scrollY = !double.IsNaN(h);
            Root.Width = scrollX ? w : Math.Max(0, vw - (scrollY ? ShellScrollBar : 0));
            Root.Height = scrollY ? h : Math.Max(0, vh - (scrollX ? ShellScrollBar : 0));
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
