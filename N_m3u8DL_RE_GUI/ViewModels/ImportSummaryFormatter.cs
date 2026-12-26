#nullable enable
using System;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// Formats visible import summary text when a cURL command, browser capture,
/// or batch list is pasted or imported into the New Download form.
/// </summary>
public static class ImportSummaryFormatter
{
    public static string FormatStreamImport(int linkCount, int headerCount, string? quality = null)
    {
        var qualitySnippet = string.Empty;
        if (!string.IsNullOrWhiteSpace(quality))
        {
            var qualityTemplate = LanguageService.Default.GetString("Str_StatusImportedQuality", " (Quality: {0})");
            qualitySnippet = string.Format(qualityTemplate, quality.Trim());
        }

        var template = LanguageService.Default.GetString(
            "Str_ImportSummaryStream",
            "Imported stream: {0} link, {1} header(s){2}.");

        return string.Format(template, linkCount, headerCount, qualitySnippet);
    }

    /// <summary>Counts the valid links in pasted multi-line text (comments and blank lines skipped).</summary>
    public static int CountPastedLinks(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return 0;

        var count = 0;
        foreach (var line in payload.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (BatchInputParser.TryParse(line, out _))
                count++;
        }
        return count;
    }

    public static string FormatBatchImport(int linkCount)
    {
        var template = LanguageService.Default.GetString(
            "Str_ImportSummaryBatch",
            "Batch list: {0} links imported.");

        return string.Format(template, linkCount);
    }
}
