#nullable enable
using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using N_m3u8DL_RE_GUI.Core.NativeBridge;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

public class NativeHostRegistrarTests : IDisposable
{
    // Register() writes to the real profile. Left like that, the browser extension of whoever runs
    // the tests would start testhost.exe in place of their app.
    private readonly (string Path, byte[]? Content)[] _before = new[] { "native-host.json", "native-host-firefox.json" }
        .Select(name => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "N_m3u8DL_RE_GUI", name))
        .Select(path => (path, File.Exists(path) ? File.ReadAllBytes(path) : null))
        .ToArray();

    public void Dispose()
    {
        foreach (var (path, content) in _before)
        {
            if (content == null)
                File.Delete(path);
            else
                File.WriteAllBytes(path, content);
        }
    }

    [Fact]
    public void Register_DoesNotThrow()
    {
        // Calling Register() should be completely exception-safe even if registry or file IO has issues.
        var exception = Record.Exception(() => NativeHostRegistrar.Register());
        Assert.Null(exception);
    }

    [Fact]
    public void Register_WritesManifestToLocalAppData()
    {
        NativeHostRegistrar.Register();

        var manifestPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "N_m3u8DL_RE_GUI",
            "native-host.json");

        Assert.True(File.Exists(manifestPath), "Manifest file should be written to LocalAppData");
        var content = File.ReadAllText(manifestPath);
        Assert.Contains(NativeHostManifest.HostName, content);
        Assert.Contains(NativeHostManifest.AllowedOrigin, content);
    }

    [Fact]
    public void Register_WritesFirefoxManifestToLocalAppData()
    {
        NativeHostRegistrar.Register();

        var manifestPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "N_m3u8DL_RE_GUI",
            "native-host-firefox.json");

        Assert.True(File.Exists(manifestPath), "Firefox manifest file should be written to LocalAppData");
        var content = File.ReadAllText(manifestPath);
        Assert.Contains(NativeHostManifest.HostName, content);
        Assert.Contains(NativeHostManifest.FirefoxExtensionId, content);
        Assert.DoesNotContain("allowed_origins", content);
    }
}
