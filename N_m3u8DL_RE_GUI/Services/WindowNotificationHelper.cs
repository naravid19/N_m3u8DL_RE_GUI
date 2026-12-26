#nullable enable
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace N_m3u8DL_RE_GUI.Services;

/// <summary>
/// Native window notification helpers (taskbar flashing).
/// </summary>
internal static class WindowNotificationHelper
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    private const uint FLASHW_ALL = 3;
    private const uint FLASHW_TIMERNOFG = 12;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    /// <summary>
    /// Pulses the taskbar icon when a window is in the background.
    /// Does not throw if unsupported or failed.
    /// </summary>
    public static void Flash(Window window)
    {
        try
        {
            if (window.IsActive)
                return;

            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            var info = new FLASHWINFO
            {
                cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(),
                hwnd = hwnd,
                dwFlags = FLASHW_ALL | FLASHW_TIMERNOFG,
                uCount = 3,
                dwTimeout = 0
            };
            FlashWindowEx(ref info);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"WindowNotificationHelper.Flash encountered an exception: {ex.Message}");
        }
    }
}
