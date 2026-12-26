#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace N_m3u8DL_RE_GUI.Core.Services;

public enum UpdateFailure
{
    /// <summary>The release could not be fetched.</summary>
    Download,

    /// <summary>What arrived is not the release: wrong checksum, not a zip, another version.</summary>
    Damaged,

    /// <summary>The app folder cannot be written, or the disk is full.</summary>
    Folder
}

public sealed class UpdateException(UpdateFailure reason, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public UpdateFailure Reason { get; } = reason;
}

/// <summary>
/// Updates the app in its own folder, so the settings beside the exe, the Unpacked
/// Extension Directory the browser loads and the path the browser starts all stay where they are.
///
/// <see cref="DownloadAsync"/> runs in the old app and changes nothing outside the work folder.
/// <see cref="Apply"/> runs in the new exe, from the work folder, once the old app has closed:
/// a running .NET single-file exe still reads itself, so it must not replace itself.
///
/// The checksums come from the same release as the zip. They catch a damaged download, not a
/// stolen GitHub account.
/// </summary>
public sealed class AppUpdater
{
    public const string ExeName = "N_m3u8DL_RE_GUI.exe";

    /// <summary>First argument of the new exe when it is started to install itself; the app folder follows.</summary>
    public const string ApplyArgument = "--apply-update";

    /// <summary>Third argument: open the app again afterwards.</summary>
    public const string RestartArgument = "--restart";

    private const string WorkFolder = ".update";
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(30);
    private static readonly HttpClient SharedClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly HttpClient _client;
    private readonly string _downloads;

    public AppUpdater()
    {
        _client = SharedClient;
        _downloads = $"{GitHubUpdateCheckService.Site}/naravid19/N_m3u8DL_RE_GUI/releases/download/";
    }

    /// <summary>Test seam, as in <see cref="GitHubUpdateCheckService"/>.</summary>
    public AppUpdater(HttpMessageHandler handler, string downloads)
    {
        _client = new HttpClient(handler);
        _downloads = downloads;
    }

    /// <summary>Downloads a release, checks it and unpacks it inside the app folder.</summary>
    /// <param name="tag">Release tag, such as v2.2.0.</param>
    /// <param name="appDir">Folder of the installed app.</param>
    /// <param name="progress">Downloaded share of the zip, 0 to 1.</param>
    /// <param name="ct">Cancels the download.</param>
    /// <returns>The folder with the new version, for <see cref="Apply"/>.</returns>
    /// <exception cref="UpdateException">It did not work; the installed app is unchanged.</exception>
    public async Task<string> DownloadAsync(string tag, string appDir, IProgress<double>? progress, CancellationToken ct)
    {
        if (!Regex.IsMatch(tag, @"\Av[0-9]+\.[0-9]+\.[0-9]+\z"))
            throw new ArgumentException($"Not a release tag: {tag}", nameof(tag));

        var name = $"N_m3u8DL_RE_GUI_{tag}";
        var work = Path.Combine(appDir, WorkFolder);
        var zip = Path.Combine(work, name + ".zip");
        try
        {
            PutBack(appDir);
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
            Directory.CreateDirectory(work);

            var expected = await ReadChecksumAsync(tag, name + ".zip", ct).ConfigureAwait(false);
            var actual = await DownloadFileAsync($"{_downloads}{tag}/{name}.zip", zip, progress, ct).ConfigureAwait(false);
            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                throw new UpdateException(UpdateFailure.Damaged, $"SHA-256 is {actual}, the release says {expected}.");

            var unpacked = Path.Combine(work, "unpacked");
            await Task.Run(() => ZipFile.ExtractToDirectory(zip, unpacked), ct).ConfigureAwait(false);
            File.Delete(zip);

            var folder = Path.Combine(unpacked, name);
            var version = VersionOf(Path.Combine(folder, ExeName));
            if (version is null || $"v{version.ToString(3)}" != tag)
                throw new UpdateException(UpdateFailure.Damaged, $"The {tag} zip holds version {version?.ToString() ?? "unknown"}.");
            ct.ThrowIfCancellationRequested();   // unpacking does not stop halfway
            return folder;
        }
        catch (Exception ex)
        {
            CleanUp(appDir);
            ct.ThrowIfCancellationRequested();
            if (ex is UpdateException)
                throw;
            throw new UpdateException(ex switch
            {
                HttpRequestException or HttpIOException or OperationCanceledException => UpdateFailure.Download,
                InvalidDataException => UpdateFailure.Damaged,
                _ => UpdateFailure.Folder
            }, ex.Message, ex);
        }
    }

    /// <summary>
    /// Puts the new version over the installed one, the exe last. Files the new version does not
    /// have, such as the settings, are not touched. If one file cannot be replaced, every file
    /// already replaced is put back; after a power cut, <see cref="CleanUp"/> does that.
    /// </summary>
    /// <param name="newDir">Folder with the new version.</param>
    /// <param name="appDir">Folder of the installed app, which must have closed.</param>
    /// <param name="patience">How long to wait for the app to close and for locked files.</param>
    public static void Apply(string newDir, string appDir, TimeSpan patience)
    {
        var clock = Stopwatch.StartNew();
        var backups = BackupsOf(appDir);
        var incoming = Path.Combine(appDir, WorkFolder, "incoming");

        // Windows refuses this while any copy of the app runs from here.
        Patiently(() => EnsureFree(Path.Combine(appDir, ExeName)));

        var added = new List<string>();
        try
        {
            foreach (var source in Directory.EnumerateFiles(newDir, "*", SearchOption.AllDirectories)
                         .OrderBy(f => Path.GetRelativePath(newDir, f) == ExeName)
                         .ThenBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                Patiently(() => Install(Path.GetRelativePath(newDir, source), source));
            }
        }
        catch
        {
            clock.Restart();
            try
            {
                Patiently(() => PutBack(appDir));
                Patiently(() => added.ForEach(File.Delete));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine($"[Update] Not every file is back yet, the next start goes on: {ex.Message}");
            }
            throw;
        }

        void Install(string name, string source)
        {
            var target = Path.Combine(appDir, name);
            if (KeepsInstalled(name, target, source) || SameContent(target, source))
                return;

            var isNew = !File.Exists(target);
            if (!isNew) EnsureFree(target);   // before 120 MB are copied for nothing
            // The exe goes last and in one step, so it never has to be put back.
            if (!isNew && name != ExeName)
                Place(target, Path.Combine(backups, name));
            Place(source, target);
            if (isNew) added.Add(target);
        }

        static void EnsureFree(string file) =>
            File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();

        // Copied to the disk first, then renamed: the rename is one step, so a power cut
        // leaves the old file or the new one, never half of one.
        void Place(string source, string target)
        {
            Directory.CreateDirectory(incoming);
            var next = Path.Combine(incoming, "next");
            File.Copy(source, next, overwrite: true);
            using (var copy = File.OpenWrite(next))
                copy.Flush(flushToDisk: true);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(next, target, overwrite: true);
        }

        void Patiently(Action action)
        {
            while (true)
            {
                try
                {
                    action();
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && clock.Elapsed < patience)
                {
                    Thread.Sleep(200);
                }
            }
        }
    }

    /// <summary>
    /// Undoes an update that stopped halfway and removes what an update left in the app folder.
    /// Failing is harmless: the next start tries again.
    /// </summary>
    public static void CleanUp(string appDir)
    {
        try
        {
            PutBack(appDir);
            var work = Path.Combine(appDir, WorkFolder);
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"[Update] Could not remove the work folder: {ex.Message}");
        }
    }

    /// <summary>
    /// Backups carry the version of the exe they belong to. The exe is replaced last, so as soon
    /// as it is another version the update is complete and these backups are nobody's.
    /// </summary>
    private static string BackupsOf(string appDir) =>
        Path.Combine(appDir, WorkFolder, $"old-{VersionOf(Path.Combine(appDir, ExeName))}");

    /// <summary>
    /// Puts back every file that an unfinished update replaced. Can stop anywhere and run again.
    /// </summary>
    // ponytail: files the new version added stay after a power cut; the old version ignores them.
    private static void PutBack(string appDir)
    {
        var backups = BackupsOf(appDir);
        if (!Directory.Exists(backups)) return;
        Exception? held = null;
        foreach (var backup in Directory.GetFiles(backups, "*", SearchOption.AllDirectories))
        {
            try
            {
                File.Move(backup, Path.Combine(appDir, Path.GetRelativePath(backups, backup)), overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                held = ex;   // one file in use must not keep the others from going back
            }
        }
        if (held is not null)
            throw new IOException($"A file could not be put back: {held.Message}", held);
    }

    /// <summary>The engine and ffmpeg can be updated by hand; a newer one than ours stays. They lie beside the exe, never in a subfolder.</summary>
    private static bool KeepsInstalled(string name, string installed, string packaged)
    {
        if (name == ExeName || Path.GetFileName(name) != name || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(installed))
            return false;

        if (VersionOf(installed) is { } mine && VersionOf(packaged) is { } ours && mine != ours)
            return mine > ours;

        // Engine builds share one version and ffmpeg carries none, so there the build date tells.
        return LinkedAt(installed) is { } myBuild && LinkedAt(packaged) is { } ourBuild
            ? myBuild > ourBuild
            : File.GetLastWriteTimeUtc(installed) > File.GetLastWriteTimeUtc(packaged);
    }

    /// <summary>When the program was built, by its own header. Null when the header holds no date: some linkers write 0 or a hash.</summary>
    private static DateTimeOffset? LinkedAt(string exe)
    {
        try
        {
            using var reader = new PEReader(File.OpenRead(exe));
            var stamp = DateTimeOffset.FromUnixTimeSeconds((uint)reader.PEHeaders.CoffHeader.TimeDateStamp);
            return stamp.Year >= 2010 && stamp < DateTimeOffset.UtcNow.AddDays(1) ? stamp : null;
        }
        catch (BadImageFormatException ex)
        {
            Trace.WriteLine($"[Update] {exe} is no program: {ex.Message}");
            return null;
        }
    }

    /// <summary>The engine and ffmpeg rarely change; writing their 120 MB again only makes the restart slow.</summary>
    private static bool SameContent(string installed, string packaged)
    {
        if (!File.Exists(installed) || new FileInfo(installed).Length != new FileInfo(packaged).Length)
            return false;
        using var a = File.OpenRead(installed);
        using var b = File.OpenRead(packaged);
        return SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));
    }

    private static Version? VersionOf(string exe)
    {
        if (!File.Exists(exe)) return null;
        var info = FileVersionInfo.GetVersionInfo(exe);
        return info.FileVersion is null
            ? null
            : new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }

    /// <summary>Lines are "checksum, two spaces, file name", as sha256sum writes them.</summary>
    private async Task<string> ReadChecksumAsync(string tag, string file, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(StallLimit);
        var list = await _client.GetStringAsync($"{_downloads}{tag}/SHA256SUMS.txt", limit.Token).ConfigureAwait(false);
        var line = Regex.Match(list, $@"^([0-9a-fA-F]{{64}}) [ *]{Regex.Escape(file)}\r?$", RegexOptions.Multiline);
        return line.Success
            ? line.Groups[1].Value
            : throw new UpdateException(UpdateFailure.Damaged, $"The release has no checksum for {file}.");
    }

    /// <returns>The SHA-256 of the file.</returns>
    private async Task<string> DownloadFileAsync(string url, string path, IProgress<double>? progress, CancellationToken ct)
    {
        // Per read, not for the whole file: a slow line may take long, a dead one must not hang.
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(StallLimit);

        using var response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var body = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
        await using var file = File.Create(path);
        var buffer = new byte[1 << 17];
        long done = 0;
        int read;
        while ((read = await ReadBodyAsync().ConfigureAwait(false)) > 0)
        {
            stall.CancelAfter(StallLimit);
            hash.AppendData(buffer, 0, read);
            await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            done += read;
            if (total > 0) progress?.Report((double)done / total.Value);
        }
        return Convert.ToHexString(hash.GetHashAndReset());

        // A dropped connection and a full disk are both an IOException; only here are they apart.
        async ValueTask<int> ReadBodyAsync()
        {
            try
            {
                return await body.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
            }
            catch (IOException ex)
            {
                throw new UpdateException(UpdateFailure.Download, ex.Message, ex);
            }
        }
    }
}
