#nullable enable
using System;
using System.IO;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

public static class DropOverlayFormatter
{
    public static string FormatHoverStatus(string[]? paths, Func<string, string, string>? localizer = null)
    {
        string Localize(string key, string fallback) =>
            localizer != null ? localizer(key, fallback) : LanguageService.Default.GetString(key, fallback);

        if (paths == null || paths.Length == 0 || string.IsNullOrWhiteSpace(paths[0]))
        {
            return Localize("Str_DropOverlayHint", "Drop files here to open New download. A drop never starts downloading.");
        }

        var firstPath = paths[0];
        var fileName = Path.GetFileName(firstPath);
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = firstPath;

        var destination = DropRouter.Classify(firstPath);
        var isMulti = paths.Length > 1;

        return destination switch
        {
            DropDestination.OpenAsLink when !isMulti =>
                string.Format(Localize("Str_DropHoverLink", "Destination: Opens New download with {0} as link"), fileName),
            DropDestination.OpenAsLink =>
                string.Format(Localize("Str_DropHoverLinkMulti", "Destination: Opens New download with first file ({0}) as link ({1} files dropped)"), fileName, paths.Length),

            DropDestination.BatchList when !isMulti =>
                string.Format(Localize("Str_DropHoverBatch", "Destination: Opens {0} as batch list"), fileName),
            DropDestination.BatchList =>
                string.Format(Localize("Str_DropHoverBatchMulti", "Destination: Opens first file ({0}) as batch list ({1} files dropped)"), fileName, paths.Length),

            DropDestination.HarList when !isMulti =>
                string.Format(Localize("Str_DropHoverHar", "Destination: Pick streams from {0}"), fileName),
            DropDestination.HarList =>
                string.Format(Localize("Str_DropHoverHarMulti", "Destination: Pick streams from first file ({0}) ({1} files dropped)"), fileName, paths.Length),

            _ when !isMulti =>
                Localize("Str_DropOverlayIgnored", "This file type is ignored"),
            _ =>
                string.Format(Localize("Str_DropHoverIgnoredMulti", "This file type is ignored (only the first file is used; {0} files dropped)"), paths.Length)
        };
    }
}
