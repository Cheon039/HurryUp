using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace HurryUp.Services
{
    public sealed class Win32WindowService
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

        private IntPtr _hwnd;

        public void Attach(Window window)
        {
            _hwnd = new WindowInteropHelper(window).Handle;
            ApplyToolWindowStyle();
        }

        private void ApplyToolWindowStyle()
        {
            if (_hwnd == IntPtr.Zero) return;
            int exStyle = GetWindowLong(_hwnd, GWL_EXSTYLE);
            SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
        }

        public void SetClickThrough(bool enable)
        {
            if (_hwnd == IntPtr.Zero) return;
            int exStyle = GetWindowLong(_hwnd, GWL_EXSTYLE);
            if (enable)
                exStyle |= WS_EX_TRANSPARENT;
            else
                exStyle &= ~WS_EX_TRANSPARENT;

            SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle);
        }

        public Rect GetCurrentMonitorWorkAreaInDips(Window window)
        {
            if (_hwnd == IntPtr.Zero)
                return SystemParameters.WorkArea;

            IntPtr hMonitor = MonitorFromWindow(_hwnd, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };

            if (!GetMonitorInfo(hMonitor, ref info))
                return SystemParameters.WorkArea;

            DpiScale dpi = VisualTreeHelper.GetDpi(window);
            double left = info.rcWork.Left / dpi.DpiScaleX;
            double top = info.rcWork.Top / dpi.DpiScaleY;
            double width = (info.rcWork.Right - info.rcWork.Left) / dpi.DpiScaleX;
            double height = (info.rcWork.Bottom - info.rcWork.Top) / dpi.DpiScaleY;

            return new Rect(left, top, width, height);
        }

        #region Win32 P/Invoke

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        #endregion
    }
}