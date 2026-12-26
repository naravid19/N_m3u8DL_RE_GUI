#nullable enable
namespace N_m3u8DL_RE_GUI.Core.Jobs;

/// <summary>
/// One progress report from a running job. Size, speed and time left add up the engine's own
/// numbers for every track (<see cref="TrackProgressSum"/>), or are null when it gave none.
/// </summary>
public readonly record struct DownloadProgress(
    int Percent,
    string? DownloadedSize = null,
    string? TotalSize = null,
    string? Speed = null,
    string? TimeLeft = null)
{
    public static implicit operator DownloadProgress(int percent) => new(percent);
}
