#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace N_m3u8DL_RE_GUI.Core;

/// <summary>
/// Shared input/validation helpers used by GUI and services.
/// </summary>
public static class InputValidation
{
    private static readonly HashSet<string> StartupInputExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".m3u8",
        ".json",
        ".txt",
        ".mpd"
    };

    private static readonly Regex UrlRegex = new(
        @"(https?)://[-A-Za-z0-9+&@#/%?=~_|!:,.;]+[-A-Za-z0-9+&@#/%=~_|]",
        RegexOptions.Compiled | RegexOptions.Singleline);

    public static bool IsHttpUrl(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return false;

        return Uri.TryCreate(input, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrWhiteSpace(uri.Host);
    }

    public static bool IsValidProxy(string? proxy)
    {
        if (string.IsNullOrWhiteSpace(proxy))
            return true;

        return proxy.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
               proxy.StartsWith("socks5://", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsLikelyValidInput(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return false;

        if (IsHttpUrl(input))
            return true;

        return File.Exists(input) || Directory.Exists(input);
    }

    public static bool IsSupportedStartupInputArgument(string? argument)
    {
        if (string.IsNullOrWhiteSpace(argument))
            return false;

        if (IsHttpUrl(argument))
            return true;

        if (Directory.Exists(argument))
            return true;

        var extension = Path.GetExtension(argument);
        return StartupInputExtensions.Contains(extension);
    }

    public static string ExtractFirstUrl(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        return UrlRegex.Match(text).Value;
    }

    private static readonly Regex CatchupDurationRegex = new(
        @"^\d+:\d{2}:\d{2}$",
        RegexOptions.Compiled);

    private static readonly string[] CatchupDateTimeFormats =
    [
        "yyyy-MM-dd'T'HH:mm:sszzz",
        "yyyy-MM-dd'T'HH:mm:ss'Z'",
        "yyyy-MM-dd'T'HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss"
    ];

    /// <summary>
    /// Validates VOD drop part IDs (matches upstream Util/VodPartSelector.cs).
    /// Accepts null/empty, or comma-separated items (each trimmed, as upstream does) that are N or N-M,
    /// non-negative integers up to long.MaxValue, M >= N and M - N <= 100000.
    /// </summary>
    public static bool IsValidVodPartIds(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return true;

        foreach (var raw in input.Split(','))
        {
            var range = raw.Trim().Split('-');
            if (range.Length > 2 || !long.TryParse(range[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first))
                return false;

            if (range.Length == 2)
            {
                if (!long.TryParse(range[1], NumberStyles.None, CultureInfo.InvariantCulture, out var last) ||
                    last < first || last - first > 100000)
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Validates Live catchup input (matches upstream Entity/LiveCatchup.cs).
    /// Accepts null/empty, or lookback HH:mm:ss (minutes and seconds &lt; 60, total &gt; 0),
    /// or ISO-8601 / standard date/time string.
    /// </summary>
    public static bool IsValidLiveCatchup(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return true;

        var trimmed = input.Trim();
        if (trimmed.Length == 0)
            return true;

        if (CatchupDurationRegex.IsMatch(trimmed))
        {
            var parts = trimmed.Split(':');
            if (parts.Length == 3 &&
                long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hours) &&
                long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) &&
                long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            {
                if (minutes < 60 && seconds < 60)
                {
                    var total = hours * 3600 + minutes * 60 + seconds;
                    if (total > 0)
                        return true;
                }
            }
            return false;
        }

        return DateTimeOffset.TryParseExact(
            trimmed,
            CatchupDateTimeFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces,
            out _);
    }
}
