#nullable enable
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace N_m3u8DL_RE_GUI.Services;

/// <summary>
/// Updates the native window title bar (DWM chrome) to match the active theme.
/// </summary>
internal static class TitleBarTheme
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;

    private const int DwmwaNcRenderingPolicy = 2;
    private const int DwmNcRenderingDisabled = 1;
    private const int DwmNcRenderingUseWindowStyle = 0;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>
    /// Applies dark mode state to the specified window's native caption bar.
    /// Does not throw if unsupported or failed.
    /// </summary>
    public static void Apply(Window window, bool isDark)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            int value = isDark ? 1 : 0;
            int hr = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref value, sizeof(int));
            if (hr != 0)
            {
                hr = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeLegacy, ref value, sizeof(int));
            }

            if (hr != 0)
            {
                Trace.WriteLine($"DwmSetWindowAttribute immersive dark mode not supported or returned hr=0x{hr:X8}");
                return;
            }

            // Force title bar redraw on systems that cache frame state
            int disabled = DwmNcRenderingDisabled;
            DwmSetWindowAttribute(hwnd, DwmwaNcRenderingPolicy, ref disabled, sizeof(int));
            int useWindowStyle = DwmNcRenderingUseWindowStyle;
            DwmSetWindowAttribute(hwnd, DwmwaNcRenderingPolicy, ref useWindowStyle, sizeof(int));
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"TitleBarTheme.Apply encountered an exception: {ex.Message}");
        }
    }
}
