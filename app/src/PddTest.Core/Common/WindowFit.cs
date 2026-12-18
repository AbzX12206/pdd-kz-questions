using System;

namespace PddTest.Core.Common
{
    /// <summary>Rectangle in device-independent pixels (1/96 inch).</summary>
    public readonly struct DipRect
    {
        public DipRect(double x, double y, double width, double height)
        {
            X = x; Y = y; Width = width; Height = height;
        }

        public double X { get; }
        public double Y { get; }
        public double Width { get; }
        public double Height { get; }
        public double Right => X + Width;
        public double Bottom => Y + Height;

        public bool Contains(DipRect r, double tolerance = 0.5) =>
            r.X >= X - tolerance && r.Y >= Y - tolerance && r.Right <= Right + tolerance && r.Bottom <= Bottom + tolerance;

        public override string ToString() => $"{X:0.#},{Y:0.#} {Width:0.#}×{Height:0.#}";
    }

    /// <summary>Result of <see cref="WindowFit.Fit"/>: where the window goes and which minimum size it may use.</summary>
    public readonly struct WindowFitResult
    {
        public WindowFitResult(DipRect window, double minWidth, double minHeight)
        {
            Window = window; MinWidth = minWidth; MinHeight = minHeight;
        }

        public DipRect Window { get; }
        /// <summary>Minimum window width: the wanted minimum, but never wider than the work area.</summary>
        public double MinWidth { get; }
        public double MinHeight { get; }
    }

    /// <summary>
    /// Keeps the main window inside the work area of its monitor (the screen without the taskbar), at any Windows scale.
    /// All values are in DIPs: a 1366×768 screen at 150 % with a 48 px taskbar is a 910.7×480 DIP work area.
    /// When the work area is smaller than the wanted minimum, the minimum shrinks to the work area and the
    /// content scrolls instead (see <see cref="ContentSize"/>).
    /// </summary>
    public static class WindowFit
    {
        public const double MinWindowWidth = 960;
        public const double MinWindowHeight = 600;

        /// <summary>Work area in DIPs from a monitor's work area in device pixels and the scale (1.0 = 100 %, 2.0 = 200 %).</summary>
        public static DipRect WorkAreaToDip(int left, int top, int right, int bottom, double scale)
        {
            if (scale <= 0 || double.IsNaN(scale)) scale = 1;
            return new DipRect(left / scale, top / scale, (right - left) / scale, (bottom - top) / scale);
        }

        public static WindowFitResult Fit(DipRect workArea, DipRect window, double minWidth = MinWindowWidth, double minHeight = MinWindowHeight)
        {
            double minW = Math.Min(minWidth, workArea.Width);
            double minH = Math.Min(minHeight, workArea.Height);
            double w = Clamp(double.IsNaN(window.Width) ? minWidth : window.Width, minW, workArea.Width);
            double h = Clamp(double.IsNaN(window.Height) ? minHeight : window.Height, minH, workArea.Height);
            double x = double.IsNaN(window.X) ? workArea.X + (workArea.Width - w) / 2 : window.X;
            double y = double.IsNaN(window.Y) ? workArea.Y + (workArea.Height - h) / 2 : window.Y;
            x = Clamp(x, workArea.X, workArea.Right - w);
            y = Clamp(y, workArea.Y, workArea.Bottom - h);
            return new WindowFitResult(new DipRect(x, y, w, h), minW, minH);
        }

        /// <summary>
        /// Size of the page content inside a client area (viewport). The content never gets smaller than the
        /// minimum; when the viewport is smaller, the content keeps the minimum and the shell scrolls.
        /// NaN means "fill the viewport".
        /// </summary>
        public static (double Width, double Height) ContentSize(double viewportWidth, double viewportHeight, double minContentWidth, double minContentHeight)
        {
            double w = viewportWidth + 0.5 < minContentWidth ? minContentWidth : double.NaN;
            double h = viewportHeight + 0.5 < minContentHeight ? minContentHeight : double.NaN;
            return (w, h);
        }

        private static double Clamp(double v, double min, double max) => max < min ? min : Math.Max(min, Math.Min(max, v));
    }
}
