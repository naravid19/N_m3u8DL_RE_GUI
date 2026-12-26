#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace N_m3u8DL_RE_GUI.Views;

/// <summary>
/// Keeps a window inside the work area of the monitor it is on. A 1280x720 display at 150% leaves
/// about 448 px of height: a window taller than that, or with a larger minimum, puts its bottom
/// buttons behind the taskbar.
/// </summary>
public static class WorkAreaFit
{
    public static void Apply(Window window) => Apply(window, WorkAreaOf(window));

    public static void Apply(Window window, Rect work)
    {
        window.MinWidth = Math.Min(window.MinWidth, work.Width);
        window.MinHeight = Math.Min(window.MinHeight, work.Height);
        window.MaxHeight = Math.Min(window.MaxHeight, work.Height);

        // Width and Height are NaN while SizeToContent sizes the window; ActualWidth is 0 before it shows.
        double width = double.IsNaN(window.Width) ? window.ActualWidth : window.Width;
        double height = double.IsNaN(window.Height) ? window.ActualHeight : window.Height;
        if (width > work.Width)
            window.Width = width = work.Width;
        if (height > work.Height)
            window.Height = height = work.Height;

        if (!double.IsNaN(window.Left))
            window.Left = Math.Clamp(window.Left, work.Left, Math.Max(work.Left, work.Right - width));
        if (!double.IsNaN(window.Top))
            window.Top = Math.Clamp(window.Top, work.Top, Math.Max(work.Top, work.Bottom - height));
    }

    /// <summary>
    /// The work area, in WPF units, of the monitor the window (or, before it has a handle, its
    /// owner) is on. The primary monitor's when neither has a handle yet.
    /// </summary>
    public static Rect WorkAreaOf(Window window)
    {
        var target = new WindowInteropHelper(window).Handle != IntPtr.Zero ? window : window.Owner;
        var hwnd = target == null ? IntPtr.Zero : new WindowInteropHelper(target).Handle;
        if (hwnd == IntPtr.Zero)
            return SystemParameters.WorkArea;

        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, MonitorDefaultToNearest), ref info))
            return SystemParameters.WorkArea;

        // Pixels to WPF units at the window's own scaling, which is its monitor's.
        var dpi = VisualTreeHelper.GetDpi(target!);
        var r = info.Work;
        return new Rect(r.Left / dpi.DpiScaleX, r.Top / dpi.DpiScaleY,
                        (r.Right - r.Left) / dpi.DpiScaleX, (r.Bottom - r.Top) / dpi.DpiScaleY);
    }

    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Bounds Monitor;
        public Bounds Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
