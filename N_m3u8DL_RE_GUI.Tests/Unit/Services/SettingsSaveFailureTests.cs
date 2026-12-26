#nullable enable
using System;
using System.IO;
using System.Text;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

public class SettingsSaveFailureTests
{
    [Fact]
    public void Save_WhenWriteFails_LeavesOriginalFileByteForByteUnchangedAndReportsFailure()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "settings_save_fail_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var configFile = Path.Combine(tempDir, "config.txt");

        try
        {
            var initialBytes = Encoding.UTF8.GetBytes("Key=InitialValue;Theme=Dark;MaxConcurrentJobs=2");
            File.WriteAllBytes(configFile, initialBytes);

            var service = new ConfigService();
            var newState = new AppConfigState();
            newState.Set("Key", "OverwrittenNewValue");
            newState.Set("Theme", "Light");
            newState.Set("MaxConcurrentJobs", "8");

            // Lock the target file exclusively with FileShare.None so AtomicFile cannot overwrite it
            using (var lockStream = new FileStream(configFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var success = service.Save(configFile, newState);
                Assert.False(success, "ConfigService.Save must report false when target file write fails");
            }

            // Verify that the existing settings file is byte-for-byte unchanged
            var currentBytes = File.ReadAllBytes(configFile);
            Assert.Equal(initialBytes, currentBytes);

            // Verify that the temporary sibling file was cleaned up by AtomicFile
            Assert.False(File.Exists(configFile + ".tmp"), "AtomicFile must clean up temporary sibling on failure");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try
                {
                    Directory.Delete(tempDir, recursive: true);
                }
                catch
                {
                }
            }
        }
    }
}
