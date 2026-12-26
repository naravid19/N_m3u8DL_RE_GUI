#nullable enable
using System;
using System.IO;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// Validates engine (N_m3u8DL-RE) and ffmpeg executable paths for the Settings page.
/// Returns a localized error message string on failure, or null when valid.
/// </summary>
public static class SettingsPathValidation
{
    public static bool IsExecutableOnPath(string exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName)) return false;

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathEnv)) return false;

        var entries = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var entry in entries)
        {
            var dir = entry.Trim();
            if (string.IsNullOrEmpty(dir)) continue;
            try
            {
                var candidate = Path.Combine(dir, exeName);
                if (File.Exists(candidate)) return true;
                if (!exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(candidate + ".exe")) return true;
                }
            }
            catch
            {
                // Ignore invalid PATH directory entries
            }
        }
        return false;
    }

    private static bool TryResolveCandidate(
        string candidatePath,
        Func<string, bool> fileExists,
        Func<string, bool>? isOnPath)
    {
        try
        {
            if (fileExists(candidatePath))
                return true;

            if (!Path.IsPathRooted(candidatePath))
            {
                var baseCandidate = Path.Combine(AppContext.BaseDirectory, candidatePath);
                if (fileExists(baseCandidate))
                    return true;

                var curCandidate = Path.Combine(Environment.CurrentDirectory, candidatePath);
                if (fileExists(curCandidate))
                    return true;

                if (isOnPath != null && (isOnPath(candidatePath) || (!candidatePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && isOnPath(candidatePath + ".exe"))))
                    return true;
            }
        }
        catch
        {
            // Ignore path format errors during candidate check
        }
        return false;
    }

    public static string? ValidateEnginePath(
        string? path,
        Func<string, bool>? fileExists = null,
        Func<string, bool>? directoryExists = null)
    {
        fileExists ??= File.Exists;
        directoryExists ??= Directory.Exists;

        if (string.IsNullOrWhiteSpace(path))
        {
            return LanguageService.Default.GetString(
                "Str_EnginePathMissing",
                "N_m3u8DL-RE.exe was not found. Browse to it, or use Get engine.");
        }

        var trimmed = path.Trim();

        try
        {
            if (directoryExists(trimmed))
            {
                return LanguageService.Default.GetString(
                    "Str_PathIsDirectory",
                    "The specified path is a folder, not an executable file.");
            }
        }
        catch
        {
            // Invalid path syntax
        }

        if (TryResolveCandidate(trimmed, fileExists, isOnPath: null))
        {
            return null;
        }

        return LanguageService.Default.GetString(
            "Str_EnginePathNotFoundAtPath",
            "N_m3u8DL-RE.exe was not found at this path. Browse to it, or use Get engine.");
    }

    public static string? ValidateFFmpegPath(
        string? path,
        Func<string, bool>? fileExists = null,
        Func<string, bool>? directoryExists = null,
        Func<string, bool>? isOnPath = null)
    {
        fileExists ??= File.Exists;
        directoryExists ??= Directory.Exists;
        isOnPath ??= IsExecutableOnPath;

        var trimmed = path?.Trim() ?? string.Empty;

        // If empty or default "ffmpeg.exe" / "ffmpeg": check next to app or on PATH
        if (string.IsNullOrEmpty(trimmed) ||
            trimmed.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("ffmpeg", StringComparison.OrdinalIgnoreCase))
        {
            if (TryResolveCandidate("ffmpeg.exe", fileExists, isOnPath) ||
                (isOnPath != null && isOnPath("ffmpeg")))
            {
                return null;
            }

            return LanguageService.Default.GetString(
                "Str_FFmpegPathMissing",
                "ffmpeg.exe was not found. Browse to it or put it next to this app. Merging needs it.");
        }

        try
        {
            if (directoryExists(trimmed))
            {
                return LanguageService.Default.GetString(
                    "Str_PathIsDirectory",
                    "The specified path is a folder, not an executable file.");
            }
        }
        catch
        {
        }

        if (TryResolveCandidate(trimmed, fileExists, isOnPath))
        {
            return null;
        }

        return LanguageService.Default.GetString(
            "Str_FFmpegPathMissing",
            "ffmpeg.exe was not found. Browse to it or put it next to this app. Merging needs it.");
    }
}
