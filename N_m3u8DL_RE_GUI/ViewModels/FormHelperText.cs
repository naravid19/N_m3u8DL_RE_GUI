#nullable enable
using System;
using System.IO;
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// The one-line helper texts on the New download form: what the link is, how much room the save
/// folder's drive has, and how many fields need fixing before Start.
/// </summary>
public static class FormHelperText
{
    /// <summary>"HLS playlist (.m3u8) · 3 headers attached", "Local file", or empty for an empty link.</summary>
    public static string Link(string? input, int headerCount, Func<string, bool>? fileExists = null)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var text = input.Trim();
        // Only local paths are checked: File.Exists on a UNC (\\server) path stalls the UI thread on every keystroke.
        if (!text.StartsWith(@"\\", StringComparison.Ordinal) && Path.IsPathFullyQualified(text) &&
            (fileExists ?? File.Exists)(text))
            return Text("Str_LinkLocalFile", "Local file");

        var kind = JobSublineBuilder.FormatOf(text) switch
        {
            "HLS" => Text("Str_LinkHls", "HLS playlist (.m3u8)"),
            "DASH" => Text("Str_LinkDash", "DASH manifest (.mpd)"),
            "MSS" => Text("Str_LinkMss", "Smooth Streaming manifest (.ism)"),
            _ => Text("Str_LinkStream", "Stream link")
        };
        return headerCount switch
        {
            <= 0 => kind,
            1 => kind + " · " + Text("Str_LinkHeaderOne", "1 header attached"),
            _ => kind + " · " + string.Format(Text("Str_LinkHeaders", "{0} headers attached"), headerCount)
        };
    }

    /// <summary>
    /// "412.0 GB free" for a folder on a local drive, or null when that cannot be read: empty,
    /// relative, UNC or network paths, a missing drive, or any I/O error. Never throws.
    /// </summary>
    /// <param name="freeBytesOfRoot">Free bytes of a drive root such as <c>D:\</c>; null when unreadable. Tests pass a fake.</param>
    public static string? FreeSpace(string? folder, Func<string, long?>? freeBytesOfRoot = null)
    {
        if (string.IsNullOrWhiteSpace(folder))
            return null;
        try
        {
            var path = folder.Trim();
            // UNC and \\?\ device paths: a network share can stall the UI thread, so never ask.
            if (path.StartsWith(@"\\", StringComparison.Ordinal) || !Path.IsPathFullyQualified(path) ||
                path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                return null;
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root))
                return null;
            var free = (freeBytesOfRoot ?? LocalDriveFreeBytes)(root);
            return free is long bytes
                ? string.Format(Text("Str_FreeSpace", "{0} free"), ResumeBannerText.FormatByteSize(bytes))
                : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>"Fix 1 thing before this can start." / "Fix 3 things before this can start.", or null for none.</summary>
    public static string? ErrorSummary(int count) => count switch
    {
        <= 0 => null,
        1 => Text("Str_FixOneThing", "Fix 1 thing before this can start."),
        _ => string.Format(Text("Str_FixThings", "Fix {0} things before this can start."), count)
    };

    private static long? LocalDriveFreeBytes(string root)
    {
        var drive = new DriveInfo(root);
        // A mapped network drive can stall like a UNC path does.
        return drive.DriveType != DriveType.Network && drive.IsReady ? drive.AvailableFreeSpace : null;
    }

    private static string Text(string key, string fallback) => LanguageService.Default.GetString(key, fallback);
}
