#nullable enable
using System;
using System.Linq;
using System.Windows;
using Application = System.Windows.Application;

namespace N_m3u8DL_RE_GUI.Services;

/// <summary>
/// Manages runtime application theme swapping between Dark and Light palettes.
/// </summary>
public static class ThemeManager
{
    public const string Dark = "Dark";
    public const string Light = "Light";

    private const string ThemeMarker = "Themes/Theme.";

    /// <summary>
    /// Current active theme name ("Dark" or "Light").
    /// </summary>
    public static string Current { get; private set; } = Dark;

    /// <summary>
    /// Normalizes input string to a supported theme name; defaults to Dark for unknown/null values.
    /// </summary>
    public static string NormalizeThemeName(string? theme)
    {
        return string.Equals(theme, Light, StringComparison.OrdinalIgnoreCase) ? Light : Dark;
    }

    /// <summary>
    /// Applies the requested theme at runtime. Unknown names fall back to Dark.
    /// Re-applying the current theme is idempotent for dictionaries but refreshes title bars.
    /// </summary>
    public static void Apply(string? theme)
    {
        var name = NormalizeThemeName(theme);
        Current = name;

        var app = Application.Current;
        if (app == null)
            return;

        var dictionaries = app.Resources.MergedDictionaries;
        var targetMarker = $"{ThemeMarker}{name}.xaml";

        // Idempotent dictionary check:
        bool isAlreadyApplied = dictionaries.Any(d =>
            d.Source?.OriginalString?.EndsWith(targetMarker, StringComparison.OrdinalIgnoreCase) == true);

        if (!isAlreadyApplied)
        {
            for (int i = dictionaries.Count - 1; i >= 0; i--)
            {
                var src = dictionaries[i].Source?.OriginalString;
                if (src != null && src.Contains(ThemeMarker, StringComparison.OrdinalIgnoreCase))
                {
                    dictionaries.RemoveAt(i);
                }
            }

            dictionaries.Insert(0, new ResourceDictionary
            {
                Source = new Uri($"{ThemeMarker}{name}.xaml", UriKind.Relative)
            });
        }

        // Apply title bar theme to all active windows
        bool isDark = name == Dark;
        foreach (Window window in app.Windows)
        {
            TitleBarTheme.Apply(window, isDark);
        }
    }

    /// <summary>
    /// Synchronizes a window's native title bar with the current theme.
    /// Handles initial creation and sets up the SourceInitialized hook.
    /// </summary>
    public static void TrackWindow(Window window)
    {
        TitleBarTheme.Apply(window, Current == Dark);
        window.SourceInitialized += (_, _) => TitleBarTheme.Apply(window, Current == Dark);
    }
}
