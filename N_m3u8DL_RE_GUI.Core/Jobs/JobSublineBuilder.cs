#nullable enable
using System;
using System.Linq;

namespace N_m3u8DL_RE_GUI.Core.Jobs;

/// <summary>
/// Builds the second line under a download job's name, showing the source host
/// and stream format (joined by ' · ') derived solely from data the job holds.
/// </summary>
public static class JobSublineBuilder
{
    public const string Delimiter = " · ";

    /// <summary>
    /// Builds the subline for a download job.
    /// </summary>
    public static string Build(DownloadJob? job)
    {
        if (job == null) return string.Empty;
        return Build(job.Options?.Input, job.Kind);
    }

    /// <summary>
    /// Builds the subline given an input URL string (or null) and the job kind.
    /// Never throws and never invents values not known from the inputs.
    /// </summary>
    public static string Build(string? url, JobKind kind)
    {
        Uri? uri = null;
        if (!string.IsNullOrWhiteSpace(url))
            Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri);

        var host = string.IsNullOrWhiteSpace(uri?.Host) ? null : uri!.Host;
        var format = ExtractFormat(uri, kind);

        return string.Join(Delimiter, new[] { host, format }.Where(s => !string.IsNullOrEmpty(s)));
    }

    /// <summary>
    /// The stream format of a link from its path: "HLS", "DASH", "MSS", or null when unknown.
    /// Never throws.
    /// </summary>
    public static string? FormatOf(string? url)
    {
        Uri? uri = null;
        if (!string.IsNullOrWhiteSpace(url))
            Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri);
        return ExtractFormat(uri, JobKind.Engine);
    }

    private static string? ExtractFormat(Uri? uri, JobKind kind)
    {
        if (kind == JobKind.Abyss)
        {
            return "Abyss player";
        }

        if (uri == null)
        {
            return null;
        }

        var path = uri.AbsolutePath;

        if (path.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase))
        {
            return "HLS";
        }

        if (path.EndsWith(".mpd", StringComparison.OrdinalIgnoreCase))
        {
            return "DASH";
        }

        if (path.EndsWith(".ism", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".isml", StringComparison.OrdinalIgnoreCase) ||
            path.Contains(".ism/", StringComparison.OrdinalIgnoreCase) ||
            path.Contains(".isml/", StringComparison.OrdinalIgnoreCase))
        {
            return "MSS";
        }

        return null;
    }
}
