#nullable enable
using System;
using System.Text.RegularExpressions;

namespace N_m3u8DL_RE_GUI.Core;

public enum LogLevel
{
    Info,
    Warn,
    Error,
    Debug,
    Other
}

/// <summary>
/// Classifies raw log lines by severity level for display in the UI.
/// Pure function; does not mutate input or depend on UI state.
/// </summary>
public static class LogLevelClassifier
{
    // "00:04:53.149 WARN : rest" or "22:36:19.034 ERROR: Failed" — anchored to line start.
    private static readonly Regex RecordStampPattern = new(
        @"^\d{2}:\d{2}:\d{2}\.\d{3}\s+(INFO|WARN|ERROR|EXTRA|DEBUG)\s*:",
        RegexOptions.Compiled);

    // Same stamp, WARN or ERROR only, with the message captured.
    private static readonly Regex ProblemPattern = new(
        @"^\d{2}:\d{2}:\d{2}\.\d{3}\s+(?:WARN|ERROR)\s*:\s*(.+?)\s*$",
        RegexOptions.Compiled);

    /// <summary>
    /// The message of an engine WARN or ERROR record, or null for any other line. The engine's
    /// closing "ERROR: Failed" names no cause, so it returns null too.
    /// </summary>
    public static string? ProblemText(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;
        var match = ProblemPattern.Match(line);
        if (!match.Success)
            return null;
        var text = match.Groups[1].Value;
        return text.Equals("Failed", StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    /// <summary>True for an engine record that the engine itself would not print at the given <c>--log-level</c>.</summary>
    public static bool IsHiddenAt(string engineLevel, string line)
    {
        var record = RecordStampPattern.Match(line);
        return record.Success && engineLevel switch
        {
            "OFF" => true,
            "ERROR" => record.Groups[1].Value != "ERROR",
            "WARN" => record.Groups[1].Value is not ("ERROR" or "WARN"),
            _ => false
        };
    }

    /// <summary>
    /// Classifies a log line into a <see cref="LogLevel"/>.
    /// </summary>
    public static LogLevel Classify(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return LogLevel.Other;
        }

        var match = RecordStampPattern.Match(line);
        if (match.Success)
        {
            return match.Groups[1].Value switch
            {
                "INFO" => LogLevel.Info,
                "WARN" => LogLevel.Warn,
                "ERROR" => LogLevel.Error,
                "EXTRA" or "DEBUG" => LogLevel.Debug,
                _ => LogLevel.Other
            };
        }

        // Progress bar rows from the engine:
        if (line.StartsWith("Vid ", StringComparison.Ordinal)
            || line.StartsWith("Aud ", StringComparison.Ordinal)
            || line.StartsWith("Sub ", StringComparison.Ordinal))
        {
            return LogLevel.Other;
        }

        // Repeated output suppression note:
        if (line.StartsWith("… ", StringComparison.Ordinal))
        {
            return LogLevel.Debug;
        }

        // Unstamped failure wording: GUI/Python lines carry no engine stamp.
        // shortcut: substring match, so a title or URL containing "error" turns red; tighten if reported.
        if (line.Contains("failed", StringComparison.OrdinalIgnoreCase)
            || line.Contains("error", StringComparison.OrdinalIgnoreCase)
            || line.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            return LogLevel.Error;
        }

        return LogLevel.Other;
    }
}
