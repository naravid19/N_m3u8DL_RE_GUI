#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Core.Services;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

[Collection(N_m3u8DL_RE_GUI.Tests.Fixtures.WallClockCollection.Name)]
public sealed class EngineDoctorServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "doctortest_" + Guid.NewGuid().ToString("N"));

    public EngineDoctorServiceTests()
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

    [Fact]
    public async Task RunAsync_WhenEngineOutputsValidDoctorJson_ReturnsSuccess()
    {
        var json = """
        {
          "application": "N_m3u8DL-RE 0.6.0",
          "os": "Windows",
          "tools": [
            { "name": "ffmpeg", "required": true, "status": "ok" }
          ]
        }
        """;
        var script = CreateTempScript("doctor_ok", $"echo {json.Replace("\r\n", " ").Replace("\n", " ")}");
        var service = new EngineDoctorService(script);

        var result = await service.RunAsync();

        Assert.Equal(EngineDoctorStatus.Success, result.Status);
        Assert.NotNull(result.Report);
        Assert.Equal("N_m3u8DL-RE 0.6.0", result.Report!.Application);
        Assert.Single(result.Report.Tools);
        Assert.Equal("ffmpeg", result.Report.Tools[0].Name);
    }

    [Fact]
    public async Task RunAsync_WhenEngineOutputsValidJsonWithExitCode1_ReturnsSuccess()
    {
        // When a required tool is missing, upstream doctor exits with code 1 but valid JSON
        var json = """
        {
          "application": "N_m3u8DL-RE 0.6.0",
          "tools": [
            { "name": "ffmpeg", "required": true, "status": "missing" }
          ]
        }
        """;
        var script = CreateTempScript("doctor_missing_required", $"echo {json.Replace("\r\n", " ").Replace("\n", " ")}\r\nexit /b 1");
        var service = new EngineDoctorService(script);

        var result = await service.RunAsync();

        Assert.Equal(EngineDoctorStatus.Success, result.Status);
        Assert.NotNull(result.Report);
        Assert.Equal("missing", result.Report!.Tools[0].Status);
    }

    [Fact]
    public async Task RunAsync_WhenEngineOutputsNonJsonError_ReturnsUnsupported()
    {
        var script = CreateTempScript("doctor_unknown", "echo Unrecognized command or option 'doctor'\r\nexit /b 1");
        var service = new EngineDoctorService(script);

        var result = await service.RunAsync();

        Assert.Equal(EngineDoctorStatus.Unsupported, result.Status);
        Assert.Null(result.Report);
    }

    [Fact]
    public async Task RunAsync_WhenEngineStdoutIsEmpty_ReturnsUnsupported()
    {
        var script = CreateTempScript("doctor_empty", "echo. > nul\r\nexit /b 0");
        var service = new EngineDoctorService(script);

        var result = await service.RunAsync();

        Assert.Equal(EngineDoctorStatus.Unsupported, result.Status);
        Assert.Null(result.Report);
    }

    [Fact]
    public async Task RunAsync_WhenExecutableDoesNotExist_ReturnsUnsupported()
    {
        var service = new EngineDoctorService(Path.Combine(_root, "nonexistent.exe"));

        var result = await service.RunAsync();

        Assert.Equal(EngineDoctorStatus.Unsupported, result.Status);
        Assert.Null(result.Report);
    }

    [Fact]
    public async Task RunAsync_WhenProcessHangs_TimesOutAndKillsProcess()
    {
        // Ping localhost with wait to simulate hanging process
        var script = CreateTempScript("doctor_hang", "ping -n 30 127.0.0.1 > nul");
        var service = new EngineDoctorService(script, TimeSpan.FromMilliseconds(500));

        var sw = Stopwatch.StartNew();
        var result = await service.RunAsync();
        sw.Stop();

        Assert.Equal(EngineDoctorStatus.Timeout, result.Status);
        Assert.Null(result.Report);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"Expected timeout under 10s, took {sw.Elapsed.TotalSeconds:F1}s");
    }

    [Fact]
    public async Task RunAsync_WithBundledEngine_ReturnsSuccessAndListsFfmpeg()
    {
        var enginePath = Path.Combine(ProjectSource.SolutionRoot(), "N_m3u8DL-RE.exe");
        if (!File.Exists(enginePath)) return;

        var service = new EngineDoctorService(enginePath);
        var result = await service.RunAsync();

        Assert.Equal(EngineDoctorStatus.Success, result.Status);
        Assert.NotNull(result.Report);
        Assert.Contains(result.Report!.Tools, t => t.Name == "ffmpeg" && t.Status == "ok");
    }
}
