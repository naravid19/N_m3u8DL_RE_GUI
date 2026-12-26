#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using N_m3u8DL_RE_GUI.Core.Capture;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

public sealed record HeaderPreviewRow(string Name, string Value);

/// <summary>
/// The read-only Request headers block on New download: Referer, User-Agent and Cookie when present,
/// with every cookie value masked, plus a count of the other headers.
/// </summary>
public static class RequestHeaderPreview
{
    private static readonly string[] Shown = ["Referer", "User-Agent", "Cookie"];
    private const string Mask = "••••••••••••";

    /// <remarks>
    /// Parsed by <see cref="HeaderParser"/>, like the Network summary and the Cloudflare script,
    /// so a duplicate header shows the same (last) value they use.
    /// </remarks>
    public static (IReadOnlyList<HeaderPreviewRow> Rows, int More) Build(string? headersText)
    {
        var headers = HeaderParser.Parse(headersText);
        var rows = new List<HeaderPreviewRow>();
        foreach (var name in Shown)
        {
            if (headers.TryGetValue(name, out var value))
                rows.Add(new HeaderPreviewRow(name, name == "Cookie" ? MaskCookie(value) : value));
        }
        return (rows, headers.Count - rows.Count);
    }

    private static string MaskCookie(string cookie)
    {
        var pairs = cookie.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var firstName = pairs.Select(p => p.Split('=', 2)[0].Trim()).FirstOrDefault(n => n.Length > 0);
        var count = pairs.Length == 1
            ? LanguageService.Default.GetString("Str_CookieValueOne", "(1 value)")
            : string.Format(LanguageService.Default.GetString("Str_CookieValues", "({0} values)"), pairs.Length);
        return firstName == null ? $"{Mask} {count}" : $"{firstName}={Mask} {count}";
    }
}
