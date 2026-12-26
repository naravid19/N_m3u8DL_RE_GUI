#nullable enable
using System;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// Formats badge text and accessible name for the Downloads sidebar navigation entry
/// from running and queued download counts.
/// </summary>
public static class SidebarBadge
{
    public static bool HasBadge(int running, int queued) => running > 0 || queued > 0;

    /// <summary>
    /// Returns badge text for the sidebar, e.g. "" (0/0), "2" (running only),
    /// "0 · 1" (queued only), or "3 · 1" (both).
    /// </summary>
    public static string FormatBadgeText(int running, int queued) => (running > 0, queued > 0) switch
    {
        (false, false) => string.Empty,
        (true, false) => running.ToString(),
        (false, true) => $"0 · {queued}",
        (true, true) => $"{running} · {queued}"
    };

    /// <summary>One number for the icon rail: every active job, "99+" from 100 up.</summary>
    public static string FormatRailText(int running, int queued) =>
        !HasBadge(running, queued) ? string.Empty
        : running + queued > 99 ? "99+"
        : (running + queued).ToString();

    /// <summary>
    /// Returns the accessible name for assistive technologies,
    /// e.g. "Downloads", "Downloads, 2 running", "Downloads, 1 queued", "Downloads, 2 running, 1 queued".
    /// </summary>
    public static string FormatAccessibleName(
        string baseName,
        int running,
        int queued,
        Func<string, string, string>? localizer = null)
    {
        if (string.IsNullOrWhiteSpace(baseName))
            baseName = "Downloads";

        localizer ??= LanguageService.Default.GetString;

        return (running > 0, queued > 0) switch
        {
            (false, false) => baseName,
            (true, false) => $"{baseName}, {string.Format(localizer("Str_BadgeRunningOnly", "{0} running"), running)}",
            (false, true) => $"{baseName}, {string.Format(localizer("Str_BadgeQueuedOnly", "{0} queued"), queued)}",
            (true, true) => $"{baseName}, {string.Format(localizer("Str_BadgeRunningAndQueued", "{0} running, {1} queued"), running, queued)}"
        };
    }
}
