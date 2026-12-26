#nullable enable
using System;
using System.IO;
using System.Security;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// Validates New Download fields (stream link, save folder, live catch-up) for inline display.
/// Returns a localized message on failure, or null when the field is fine.
/// </summary>
public static class NewDownloadValidation
{
    public static string? ValidateLink(string? input, bool allowEmpty = false)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return allowEmpty
                ? null
                : LanguageService.Default.GetString("Str_ErrorLinkEmpty", "Enter a stream link or file path first.");
        }

        if (!InputValidation.IsLikelyValidInput(input.Trim()))
        {
            return LanguageService.Default.GetString("Str_ErrorLinkInvalid", "Enter a valid stream link or file path.");
        }

        return null;
    }

    /// <summary>
    /// An empty folder is valid: Start falls back to the working folder, so it is not an error.
    /// </summary>
    public static string? ValidateSaveFolder(string? saveFolder)
    {
        if (string.IsNullOrWhiteSpace(saveFolder))
        {
            return null;
        }

        var trimmed = saveFolder.Trim();
        if (trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || trimmed.Contains('*') || trimmed.Contains('?'))
        {
            return InvalidSaveFolder();
        }

        try
        {
            _ = Path.GetFullPath(trimmed);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
        {
            return InvalidSaveFolder();
        }

        return null;
    }

    /// <summary>
    /// A well-formed folder that is not on disk. A notice, not an error: nothing here proves Start would fail.
    /// Touches the disk, so callers keep it off the keystroke path.
    /// </summary>
    public static string? SaveFolderNotice(string? saveFolder)
    {
        if (string.IsNullOrWhiteSpace(saveFolder) || ValidateSaveFolder(saveFolder) != null)
        {
            return null;
        }

        return Directory.Exists(saveFolder.Trim())
            ? null
            : LanguageService.Default.GetString("Str_SaveFolderNotFound", "Save folder not found.");
    }

    public static string? ValidateLiveCatchup(string? catchup)
    {
        if (string.IsNullOrWhiteSpace(catchup))
        {
            return null;
        }

        if (!InputValidation.IsValidLiveCatchup(catchup.Trim()))
        {
            return LanguageService.Default.GetString(
                "Str_InvalidLiveCatchupMsg",
                "Live catch-up format is invalid. Example: 01:00:00 or 2026-10-10T21:00:00+08:00");
        }

        return null;
    }

    private static string InvalidSaveFolder() =>
        LanguageService.Default.GetString("Str_ErrorSaveFolderInvalid", "Save folder path is invalid.");
}
