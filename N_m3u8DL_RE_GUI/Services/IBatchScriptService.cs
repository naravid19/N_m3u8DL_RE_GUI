#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace N_m3u8DL_RE_GUI.Services;

/// <summary>
/// Creates and persists batch scripts for batch download mode.
/// </summary>
public interface IBatchScriptService
{
    bool IsBatchInput(string inputPath);

    Task<BatchScriptBuildResult> BuildScriptAsync(
        string inputPath,
        string exePath,
        Func<string, Task<string>> resolveTitleAsync,
        // Gets each item's link and resolved title, so every line saves under its own name.
        Func<string, string, string> buildArgsForInput,
        CancellationToken cancellationToken = default);

    void SaveScript(string filePath, string content);
}
