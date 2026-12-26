#nullable enable
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Core.Jobs;

namespace N_m3u8DL_RE_GUI.Services;

/// <summary>
/// Interface for download service operations.
/// </summary>
public interface IDownloadService
{
    /// <summary>
    /// Start download process with given options.
    /// </summary>
    /// <param name="options">Download configuration</param>
    /// <param name="progressCallback">Receives the percent and, when the engine row carries them, size, speed and time left.</param>
    /// <param name="logCallback">Log callback</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Download result</returns>
    Task<bool> StartDownloadAsync(
        DownloadOptions options, 
        IProgress<DownloadProgress>? progressCallback = null,
        Action<string>? logCallback = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Start an arbitrary process (e.g. batch script or Python script) with process tree tracking.
    /// </summary>
    Task<bool> StartProcessAsync(
        string fileName,
        string arguments,
        Action<string>? logCallback = null,
        IProgress<DownloadProgress>? progressCallback = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Start an arbitrary process and return its exact exit code (-1 on failure or cancellation).
    /// </summary>
    Task<int> StartProcessWithExitCodeAsync(
        string fileName,
        string arguments,
        Action<string>? logCallback = null,
        IProgress<DownloadProgress>? progressCallback = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The folder with the downloaded parts when the last run left no merged file, else null.
    /// </summary>
    string? PartsDir => null;

    /// <summary>
    /// True when the last run saved every track but could not mux them into one file.
    /// </summary>
    bool MuxFailed => false;

    /// <summary>
    /// Stop current download process.
    /// </summary>
    void StopDownload();

    /// <summary>
    /// Check if download is currently running.
    /// </summary>
    bool IsDownloading { get; }
}