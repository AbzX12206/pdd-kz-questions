using System;
using System.Runtime.InteropServices;
using PddTest.Core.Common;

namespace PddTest.App.Services
{
    /// <summary>Monitor work area (screen without the taskbar) and window frame size, from Win32.</summary>
    internal static class WorkArea
    {
        public const int WM_GETMINMAXINFO = 0x0024;
        public const int WM_EXITSIZEMOVE = 0x0232;
        private const int MONITOR_DEFAULTTONEAREST = 2;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int left, top, right, bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MINMAXINFO
        {
            public POINT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor, rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

        /// <summary>Work area of the window's monitor in device pixels, relative to the monitor's own origin as Windows reports it.</summary>
        public static RECT? WorkAreaPixels(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            var mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (mon == IntPtr.Zero) return null;
            var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            return GetMonitorInfo(mon, ref info) ? info.rcWork : (RECT?)null;
        }

        public static DipRect? WorkAreaDip(IntPtr hwnd, double scale)
        {
            var r = WorkAreaPixels(hwnd);
            return r == null ? (DipRect?)null : WindowFit.WorkAreaToDip(r.Value.left, r.Value.top, r.Value.right, r.Value.bottom, scale);
        }

        /// <summary>Window rectangle in DIPs (outer frame included).</summary>
        public static DipRect? WindowDip(IntPtr hwnd, double scale)
        {
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return null;
            return WindowFit.WorkAreaToDip(r.left, r.top, r.right, r.bottom, scale);
        }

        /// <summary>Size of the frame (borders and title bar) in DIPs: window size minus client size.</summary>
        public static (double Width, double Height) FrameDip(IntPtr hwnd, double scale)
        {
            if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var w) && GetClientRect(hwnd, out var c) && scale > 0)
            {
                double fw = ((w.right - w.left) - (c.right - c.left)) / scale;
                double fh = ((w.bottom - w.top) - (c.bottom - c.top)) / scale;
                if (fw >= 0 && fh >= 0 && fw < 100 && fh < 200) return (fw, fh);
            }
            return (16, 39); // usual Windows 10/11 frame at 100 %
        }
    }
}
