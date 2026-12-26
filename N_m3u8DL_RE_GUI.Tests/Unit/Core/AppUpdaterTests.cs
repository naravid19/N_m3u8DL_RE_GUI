#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

/// <summary>Runs the updater on real files in a temp folder; only GitHub is replaced.</summary>
public sealed class AppUpdaterTests : IDisposable
{
    // Any program with a version will do as "the new app": this one has 10.0.x.
    private static readonly string VersionedExe = Path.Combine(Environment.SystemDirectory, "where.exe");
    private static readonly string Tag = TagOf(VersionedExe);

    private readonly string _root = Directory.CreateTempSubdirectory("app-updater-").FullName;
    private readonly string _app;
    private readonly Dictionary<string, byte[]> _served = new();
    private int? _dropAfter;   // the connection breaks after this many bytes of the zip

    public AppUpdaterTests()
    {
        _app = Path.Combine(_root, "app");
        Write(_app, AppUpdater.ExeName, "old exe");
        Write(_app, "m3u8_cf_bypass.py", "old script");
        Write(_app, @"extension-chrome\manifest.json", "old manifest");
        Write(_app, "config.json", "my settings");
        Write(_app, @"cf_segments\1.ts", "half a video");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task AReleaseIsDownloadedCheckedAndUnpackedWithoutTouchingTheApp()
    {
        Serve(Release());
        var seen = new List<double>();

        var folder = await Updater().DownloadAsync(Tag, _app, new Now(seen.Add), CancellationToken.None);

        Assert.Equal("new script", File.ReadAllText(Path.Combine(folder, "m3u8_cf_bypass.py")));
        Assert.True(File.Exists(Path.Combine(folder, AppUpdater.ExeName)));
        Assert.Equal(1.0, seen[^1]);
        Assert.Equal("old script", Read("m3u8_cf_bypass.py"));
    }

    [Theory]
    [InlineData("another file's checksum")]
    [InlineData("an empty list")]
    [InlineData("a list without the zip")]
    [InlineData("a program of another version")]
    [InlineData("a zip that is no zip")]
    public async Task ADamagedReleaseIsRefusedAndNothingIsLeftBehind(string fault)
    {
        var zip = fault == "a zip that is no zip" ? new byte[5000] : Release();
        Serve(zip, tag: fault == "a program of another version" ? "v9.9.9" : null);
        var sums = $"{Tag}/SHA256SUMS.txt";
        if (fault == "another file's checksum") _served[sums] = Text($"{new string('0', 64)}  {ZipName(Tag)}\n");
        if (fault == "an empty list") _served[sums] = Text("\n");
        if (fault == "a list without the zip") _served[sums] = Text($"{Sha(zip)}  another.zip\n");

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            Updater().DownloadAsync(fault == "a program of another version" ? "v9.9.9" : Tag, _app, null, CancellationToken.None));

        Assert.Equal(UpdateFailure.Damaged, error.Reason);
        Assert.False(Directory.Exists(Path.Combine(_app, ".update")));
        AssertAppUntouched();
    }

    [Fact]
    public async Task ARefusedDownloadIsToldApartFromADamagedOne()
    {
        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            Updater().DownloadAsync(Tag, _app, null, CancellationToken.None)); // nothing served: 404

        Assert.Equal(UpdateFailure.Download, error.Reason);
        Assert.False(Directory.Exists(Path.Combine(_app, ".update")));
    }

    [Fact]
    public async Task CancellingStopsTheDownloadAndRemovesIt()
    {
        Serve(Release());
        using var cancel = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Updater().DownloadAsync(Tag, _app, new Now(_ => cancel.Cancel()), cancel.Token));

        Assert.False(Directory.Exists(Path.Combine(_app, ".update")));
    }

    [Fact]
    public async Task CancellingWhileTheZipUnpacksInstallsNothing()
    {
        Serve(Release(extraFiles: 400));
        using var cancel = new CancellationTokenSource();
        var unpacking = Task.Run(() =>
        {
            while (!Directory.Exists(Path.Combine(_app, ".update", "unpacked"))) Thread.Yield();
            cancel.Cancel();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Updater().DownloadAsync(Tag, _app, null, cancel.Token));

        await unpacking;
        Assert.False(Directory.Exists(Path.Combine(_app, ".update")));
    }

    [Fact]
    public async Task AConnectionThatDropsIsNotBlamedOnTheFolder()
    {
        var zip = Release();
        Serve(zip);
        _dropAfter = zip.Length / 2;

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            Updater().DownloadAsync(Tag, _app, null, CancellationToken.None));

        Assert.Equal(UpdateFailure.Download, error.Reason);
    }

    [Fact]
    public async Task AFolderThatCannotBeWrittenIsReportedAsSuch()
    {
        Serve(Release());
        Write(_app, ".update", "a file where the work folder goes");

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            Updater().DownloadAsync(Tag, _app, null, CancellationToken.None));

        Assert.Equal(UpdateFailure.Folder, error.Reason);
    }

    [Fact]
    public async Task OnlyAReleaseTagIsAccepted() =>
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Updater().DownloadAsync("v1.0.0/../../other", _app, null, CancellationToken.None));

    [Fact]
    public void ApplyingReplacesTheAppAndKeepsWhatTheUserOwns()
    {
        var fresh = NewVersion();

        AppUpdater.Apply(fresh, _app, TimeSpan.Zero);

        Assert.Equal("new exe", Read(AppUpdater.ExeName));
        Assert.Equal("new script", Read("m3u8_cf_bypass.py"));
        Assert.Equal("new manifest", Read(@"extension-chrome\manifest.json"));
        Assert.Equal("added", Read(@"extension-chrome\lib\added.js"));
        Assert.Equal("my settings", Read("config.json"));
        Assert.Equal("half a video", Read(@"cf_segments\1.ts"));
    }

    [Fact]
    public void AToolTheUserMadeNewerIsKept()
    {
        var fresh = NewVersion();
        // By version, where both files have one.
        File.Copy(VersionedExe, Path.Combine(_app, "N_m3u8DL-RE.exe"));
        File.Copy(typeof(FactAttribute).Assembly.Location, Path.Combine(fresh, "N_m3u8DL-RE.exe")); // 2.x
        // By date, where they do not (ffmpeg).
        Write(_app, "ffmpeg.exe", "mine");
        Write(fresh, "ffmpeg.exe", "packaged");
        File.SetLastWriteTimeUtc(Path.Combine(fresh, "ffmpeg.exe"), DateTime.UtcNow.AddDays(-30));

        AppUpdater.Apply(fresh, _app, TimeSpan.Zero);

        Assert.Equal(new FileInfo(VersionedExe).Length, new FileInfo(Path.Combine(_app, "N_m3u8DL-RE.exe")).Length);
        Assert.Equal("mine", Read("ffmpeg.exe"));
    }

    [Fact]
    public void ThePythonBesideTheAppIsReplacedAsAWhole()
    {
        // Its exe and its DLL fit only each other, so a newer exe must not stay behind.
        var fresh = NewVersion();
        Write(_app, @"python\python.exe", "newer exe");
        Write(fresh, @"python\python.exe", "packaged");
        File.SetLastWriteTimeUtc(Path.Combine(fresh, @"python\python.exe"), DateTime.UtcNow.AddDays(-30));

        AppUpdater.Apply(fresh, _app, TimeSpan.Zero);

        Assert.Equal("packaged", Read(@"python\python.exe"));
    }

    // Builds of the engine share one version: 0.6.0 of October and of November are both 0.6.0.0.
    [Theory]
    [InlineData(2026, 2025, "mine")]
    [InlineData(2025, 2026, "packaged")]
    public void OfTwoToolsWithOneVersionTheOneBuiltLaterStays(int myBuild, int packagedBuild, string stays)
    {
        var fresh = NewVersion();
        var mine = BuiltIn(myBuild, Path.Combine(_app, "N_m3u8DL-RE.exe"));
        var packaged = BuiltIn(packagedBuild, Path.Combine(fresh, "N_m3u8DL-RE.exe"));
        // The date of the file says when it was unpacked, not which is newer.
        File.SetLastWriteTimeUtc(Path.Combine(stays == "mine" ? _app : fresh, "N_m3u8DL-RE.exe"), DateTime.UtcNow.AddDays(-60));

        AppUpdater.Apply(fresh, _app, TimeSpan.Zero);

        Assert.Equal(stays == "mine" ? mine : packaged, File.ReadAllBytes(Path.Combine(_app, "N_m3u8DL-RE.exe")));
    }

    [Fact]
    public void AnOlderToolIsReplaced()
    {
        var fresh = NewVersion();
        Write(_app, "ffmpeg.exe", "old");
        File.SetLastWriteTimeUtc(Path.Combine(_app, "ffmpeg.exe"), DateTime.UtcNow.AddDays(-30));
        Write(fresh, "ffmpeg.exe", "packaged");

        AppUpdater.Apply(fresh, _app, TimeSpan.Zero);

        Assert.Equal("packaged", Read("ffmpeg.exe"));
    }

    [Fact]
    public void AFileThatCannotBeReplacedPutsEveryFileBack()
    {
        var fresh = NewVersion();
        // Sorted last but for the exe, so the files before it are replaced already.
        Write(_app, "zz-last.dll", "old library");
        Write(fresh, "zz-last.dll", "new library");

        using (new FileStream(Path.Combine(_app, "zz-last.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => AppUpdater.Apply(fresh, _app, TimeSpan.Zero));

        AssertAppUntouched();
        Assert.Equal("old library", Read("zz-last.dll"));
        Assert.False(File.Exists(Path.Combine(_app, @"extension-chrome\lib\added.js")), "an added file is taken away again");
    }

    [Fact]
    public async Task PuttingAFileBackWaitsUntilItIsFree()
    {
        var fresh = NewVersion();
        Write(_app, "zz-last.dll", "old library");
        Write(fresh, "zz-last.dll", "new library");
        using var locked = new FileStream(Path.Combine(_app, "zz-last.dll"), FileMode.Open, FileAccess.Read, FileShare.Read);

        var apply = Task.Run(() => AppUpdater.Apply(fresh, _app, TimeSpan.FromSeconds(1)));
        while (Read("m3u8_cf_bypass.py") != "new script") await Task.Delay(20);
        using (new FileStream(Path.Combine(_app, "m3u8_cf_bypass.py"), FileMode.Open, FileAccess.Read, FileShare.Read))
            await Task.Delay(1500);   // a virus scanner reads it, past the moment the update gives up

        await Assert.ThrowsAnyAsync<IOException>(() => apply);
        AssertAppUntouched();
    }

    [Theory]
    [InlineData("the next start")]
    [InlineData("the next download")]
    public async Task APowerCutHalfwayLeavesTheOldVersion(string then)
    {
        var fresh = NewVersion();
        Write(_app, "zz-last.dll", "old library");
        Write(fresh, "zz-last.dll", "new library");
        var afterwards = Path.Combine(_root, "after the power cut");

        using (new FileStream(Path.Combine(_app, "zz-last.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var apply = Task.Run(() => AppUpdater.Apply(fresh, _app, TimeSpan.FromSeconds(1)));
            while (!IsReplaced()) await Task.Delay(20);
            CopyFolder(_app, afterwards);   // the disk as it is at this moment
            await Assert.ThrowsAnyAsync<IOException>(() => apply);
        }
        Assert.Equal("new script", File.ReadAllText(Path.Combine(afterwards, "m3u8_cf_bypass.py")));

        if (then == "the next start")
        {
            AppUpdater.CleanUp(afterwards);
            Assert.False(Directory.Exists(Path.Combine(afterwards, ".update")));
        }
        else
        {
            Serve(Release());
            await Updater().DownloadAsync(Tag, afterwards, null, CancellationToken.None);
        }

        Assert.Equal("old script", File.ReadAllText(Path.Combine(afterwards, "m3u8_cf_bypass.py")));
        Assert.Equal("old manifest", File.ReadAllText(Path.Combine(afterwards, @"extension-chrome\manifest.json")));

        bool IsReplaced()
        {
            try { return Read("m3u8_cf_bypass.py") == "new script"; }
            catch (IOException) { return false; }   // the updater has it open right now
        }
    }

    [Fact]
    public void AnInstalledUpdateStaysWhenItsFilesAreRemoved()
    {
        var fresh = NewVersion();
        File.Copy(typeof(FactAttribute).Assembly.Location, Path.Combine(_app, AppUpdater.ExeName), overwrite: true);   // 2.x
        File.Copy(VersionedExe, Path.Combine(fresh, AppUpdater.ExeName), overwrite: true);

        AppUpdater.Apply(fresh, _app, TimeSpan.Zero);
        AppUpdater.CleanUp(_app);

        Assert.Equal("new script", Read("m3u8_cf_bypass.py"));
        Assert.False(Directory.Exists(Path.Combine(_app, ".update")));
    }

    [Fact]
    public void AnUnchangedFileInUseIsNoObstacle()
    {
        var fresh = NewVersion();
        Write(_app, "ffmpeg.exe", "same tool");
        Write(fresh, "ffmpeg.exe", "same tool");

        using (new FileStream(Path.Combine(_app, "ffmpeg.exe"), FileMode.Open, FileAccess.Read, FileShare.Read))
            AppUpdater.Apply(fresh, _app, TimeSpan.Zero);

        Assert.Equal("new exe", Read(AppUpdater.ExeName));
    }

    [Fact]
    public void NothingIsReplacedWhileTheAppRuns()
    {
        var fresh = NewVersion();
        using (new FileStream(Path.Combine(_app, AppUpdater.ExeName), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => AppUpdater.Apply(fresh, _app, TimeSpan.Zero));

        AssertAppUntouched();
    }

    [Theory]
    [InlineData(AppUpdater.ExeName)]   // the old app is still closing
    [InlineData("m3u8_cf_bypass.py")]  // a virus scanner reads it
    public async Task ApplyingWaitsForAFileInUse(string name)
    {
        var fresh = NewVersion();
        var running = new FileStream(Path.Combine(_app, name), FileMode.Open, FileAccess.Read, FileShare.None);

        var apply = Task.Run(() => AppUpdater.Apply(fresh, _app, TimeSpan.FromSeconds(20)));
        await Task.Delay(400);
        Assert.False(apply.IsCompleted);
        // The exe goes last: until every other file is in, the app is still the old version and offers the update again.
        if (name != AppUpdater.ExeName) Assert.Equal("old exe", Read(AppUpdater.ExeName));
        running.Dispose();
        await apply;

        Assert.Equal("new exe", Read(AppUpdater.ExeName));
    }

    [Fact]
    public void CleaningUpRemovesOnlyTheWorkFolder()
    {
        Write(_app, @".update\old\x.txt", "x");

        AppUpdater.CleanUp(_app);
        AppUpdater.CleanUp(_app); // nothing left to do is fine

        Assert.False(Directory.Exists(Path.Combine(_app, ".update")));
        AssertAppUntouched();
    }

    private void AssertAppUntouched()
    {
        Assert.Equal("old exe", Read(AppUpdater.ExeName));
        Assert.Equal("old script", Read("m3u8_cf_bypass.py"));
        Assert.Equal("old manifest", Read(@"extension-chrome\manifest.json"));
        Assert.Equal("my settings", Read("config.json"));
    }

    /// <summary>An unpacked new version where the download leaves it: inside the app folder.</summary>
    private string NewVersion()
    {
        var folder = Path.Combine(_app, ".update", "unpacked", "N_m3u8DL_RE_GUI_v9.9.9");
        Write(folder, AppUpdater.ExeName, "new exe");
        Write(folder, "m3u8_cf_bypass.py", "new script");
        Write(folder, @"extension-chrome\manifest.json", "new manifest");
        Write(folder, @"extension-chrome\lib\added.js", "added");
        return folder;
    }

    private static byte[] Release(string? tag = null, int extraFiles = 0)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var folder = Path.GetFileNameWithoutExtension(ZipName(tag ?? Tag));
            zip.CreateEntryFromFile(VersionedExe, $"{folder}/{AppUpdater.ExeName}");
            using (var script = new StreamWriter(zip.CreateEntry($"{folder}/m3u8_cf_bypass.py").Open()))
                script.Write("new script");
            for (var i = 0; i < extraFiles; i++)
                zip.CreateEntry($"{folder}/extension-chrome/{i}.js").Open().Dispose();
        }
        return buffer.ToArray();
    }

    /// <summary>Serves a release the way GitHub does: the zip and its checksums under the tag.</summary>
    private void Serve(byte[] zip, string? tag = null)
    {
        tag ??= Tag;
        if (tag != Tag) zip = Release(tag);
        _served[$"{tag}/{ZipName(tag)}"] = zip;
        _served[$"{tag}/SHA256SUMS.txt"] = Text($"{new string('1', 64)}  other.zip\n{Sha(zip)}  {ZipName(tag)}\n");
    }

    private AppUpdater Updater() => new(new FakeGitHub(_served, _dropAfter), "https://example.com/download/");

    private static string ZipName(string tag) => $"N_m3u8DL_RE_GUI_{tag}.zip";
    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    private static byte[] Text(string text) => System.Text.Encoding.ASCII.GetBytes(text);

    private static string TagOf(string exe)
    {
        var info = FileVersionInfo.GetVersionInfo(exe);
        return $"v{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}";
    }

    /// <summary>A program of one fixed version whose header says it was linked in that year.</summary>
    private static byte[] BuiltIn(int year, string path)
    {
        var program = File.ReadAllBytes(VersionedExe);
        var header = BitConverter.ToInt32(program, 0x3C);
        BitConverter.GetBytes((uint)new DateTimeOffset(year, 6, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds()).CopyTo(program, header + 8);
        File.WriteAllBytes(path, program);
        return program;
    }

    private static void CopyFolder(string from, string to)
    {
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    private static void Write(string folder, string name, string text)
    {
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private string Read(string name) => File.ReadAllText(Path.Combine(_app, name));

    /// <summary>Progress&lt;T&gt; reports later, on the pool; a test needs it now.</summary>
    private sealed class Now(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    private sealed class FakeGitHub(Dictionary<string, byte[]> files, int? dropAfter) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (!files.TryGetValue(path.Replace("/download/", ""), out var body))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            HttpContent content = dropAfter is { } bytes && path.EndsWith(".zip")
                ? new StreamContent(new DroppedConnection(body[..bytes]))
                : new ByteArrayContent(body);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    /// <summary>Fails the way a reset socket does: a plain IOException in the middle of the body.</summary>
    private sealed class DroppedConnection(byte[] arrived) : MemoryStream(arrived)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
            await base.ReadAsync(buffer, ct) is > 0 and var read
                ? read
                : throw new IOException("An existing connection was forcibly closed by the remote host.");
    }
}
