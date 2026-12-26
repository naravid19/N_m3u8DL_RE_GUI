#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

public sealed class EngineUpdateCheckServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enginecheck_" + Guid.NewGuid().ToString("N"));

    public EngineUpdateCheckServiceTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[TestCleanup] {ex.Message}");
        }
    }

    private string CreateTempScript(string name, string body)
    {
        var path = Path.Combine(_root, name + ".cmd");
        File.WriteAllText(path, $"@echo off\r\n{body}\r\n");
        return path;
    }

    private sealed class FakeUpdateCheckService : IUpdateCheckService
    {
        public string? LastOwner { get; private set; }
        public string? LastRepo { get; private set; }
        public Version? LastVersion { get; private set; }
        public int CallCount { get; private set; }
        public UpdateCheckResult ResultToReturn { get; set; } =
            new(UpdateCheckStatus.UpToDate, "v0.6.0", "v0.6.0", "https://github.com/nilaoda/N_m3u8DL-RE/releases/tag/v0.6.0-beta");

        public Task<UpdateCheckResult> CheckForUpdateAsync(string owner, string repo, Version currentVersion)
        {
            CallCount++;
            LastOwner = owner;
            LastRepo = repo;
            LastVersion = currentVersion;
            return Task.FromResult(ResultToReturn);
        }
    }

    [Theory]
    [InlineData("echo 0.6.0+abc")]
    [InlineData("echo 0.6.0+abc 1>&2")]
    public async Task CheckAsync_WhenOutputContainsVersion_ParsesVersionAndCallsRemote(string echoCommand)
    {
        var script = CreateTempScript("ver_output", echoCommand);
        var fake = new FakeUpdateCheckService();
        var service = new EngineUpdateCheckService(fake, script);

        var result = await service.CheckAsync();

        Assert.Equal(new Version(0, 6, 0), result.Local);
        Assert.NotNull(result.Remote);
        Assert.Equal(1, fake.CallCount);
        Assert.Equal("nilaoda", fake.LastOwner);
        Assert.Equal("N_m3u8DL-RE", fake.LastRepo);
        Assert.Equal(new Version(0, 6, 0), fake.LastVersion);
        Assert.Equal(fake.ResultToReturn, result.Remote);
    }

    [Fact]
    public async Task CheckAsync_WhenOutputLacksVersion_ReturnsNullLocalAndDoesNotCallRemote()
    {
        var script = CreateTempScript("no_ver", "echo unrelated text without semver");
        var fake = new FakeUpdateCheckService();
        var service = new EngineUpdateCheckService(fake, script);

        var result = await service.CheckAsync();

        Assert.Null(result.Local);
        Assert.Null(result.Remote);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task CheckAsync_WhenProbeExitsWithNonZeroExitCode_ReturnsNullLocalAndDoesNotCallRemote()
    {
        var script = CreateTempScript("exit_err", "echo 0.6.0\r\nexit /b 1");
        var fake = new FakeUpdateCheckService();
        var service = new EngineUpdateCheckService(fake, script);

        var result = await service.CheckAsync();

        Assert.Null(result.Local);
        Assert.Null(result.Remote);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task CheckAsync_WhenOutputContainsIpAddress_DoesNotMatchIpAsVersion()
    {
        var script = CreateTempScript("ip_addr", "echo Connecting to 127.0.0.1:8080");
        var fake = new FakeUpdateCheckService();
        var service = new EngineUpdateCheckService(fake, script);

        var result = await service.CheckAsync();

        Assert.Null(result.Local);
        Assert.Null(result.Remote);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task CheckAsync_WhenExeDoesNotExist_ReturnsNullLocalAndDoesNotCallRemote()
    {
        var missingExe = Path.Combine(_root, "nonexistent.exe");
        var fake = new FakeUpdateCheckService();
        var service = new EngineUpdateCheckService(fake, missingExe);

        var result = await service.CheckAsync();

        Assert.Null(result.Local);
        Assert.Null(result.Remote);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task CheckAsync_WhenProbeTimesOut_ReturnsNullLocalWithinFiveSecondsAndKillsProcess()
    {
        var script = CreateTempScript("hang", "ping -n 30 127.0.0.1 >nul");
        var fake = new FakeUpdateCheckService();
        var service = new EngineUpdateCheckService(fake, script, probeTimeout: TimeSpan.FromMilliseconds(500));

        var sw = Stopwatch.StartNew();
        var result = await service.CheckAsync();
        sw.Stop();

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"Probe took {sw.Elapsed.TotalSeconds:F1}s; expected < 5s");
        Assert.Null(result.Local);
        Assert.Null(result.Remote);
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task CheckAsync_WhenCancellationTokenCanceled_ThrowsOperationCanceledException()
    {
        var script = CreateTempScript("cancel_hang", "ping -n 30 127.0.0.1 >nul");
        var fake = new FakeUpdateCheckService();
        var service = new EngineUpdateCheckService(fake, script, probeTimeout: TimeSpan.FromSeconds(10));

        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.CheckAsync(cts.Token));
        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public async Task CheckAsync_WhenRemoteReturnsCheckResult_PropagatesRemoteResult()
    {
        var script = CreateTempScript("ver_propagate", "echo 0.6.0");
        var expectedRemote = new UpdateCheckResult(
            UpdateCheckStatus.UpdateAvailable,
            "v0.6.0",
            "v0.7.0",
            "https://github.com/nilaoda/N_m3u8DL-RE/releases/tag/v0.7.0");
        var fake = new FakeUpdateCheckService { ResultToReturn = expectedRemote };
        var service = new EngineUpdateCheckService(fake, script);

        var result = await service.CheckAsync();

        Assert.Equal(new Version(0, 6, 0), result.Local);
        Assert.Equal(expectedRemote, result.Remote);
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Remote?.Status);
    }
}
