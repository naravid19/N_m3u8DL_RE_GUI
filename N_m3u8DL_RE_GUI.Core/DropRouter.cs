#nullable enable
using System;
using System.IO;

namespace N_m3u8DL_RE_GUI.Core;

public enum DropDestination
{
    Ignored = 0,
    OpenAsLink = 1,
    BatchList = 2,
    HarList = 3
}

public static class DropRouter
{
    public static DropDestination Classify(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return DropDestination.Ignored;

        if (Directory.Exists(path))
            return DropDestination.OpenAsLink;

        if (!File.Exists(path))
            return DropDestination.Ignored;

        if (DropInputRules.IsHarPath(path))
            return DropDestination.HarList;

        var ext = Path.GetExtension(path);
        if (string.Equals(ext, ".txt", StringComparison.OrdinalIgnoreCase))
            return DropDestination.BatchList;

        if (DropInputRules.IsSupportedUrlInputPath(path))
            return DropDestination.OpenAsLink;

        return DropDestination.Ignored;
    }
}
