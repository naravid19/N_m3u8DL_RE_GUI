#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

public class DownloadServiceTests
{
    [Fact]
    public void IsDownloading_Initially_ShouldBeFalse()
    {
        var service = new DownloadService();
        Assert.False(service.IsDownloading);
    }

    [Fact]
    public void StopDownload_WhenNotDownloading_ShouldNotThrow()
    {
        var service = new DownloadService();
        var exception = Record.Exception(() => service.StopDownload());
        Assert.Null(exception);
    }

    [Fact]
    public void StopDownload_MultipleCalls_ShouldBeIdempotent()
    {
        var service = new DownloadService();
        service.StopDownload();
        service.StopDownload();
        service.StopDownload();
        Assert.False(service.IsDownloading);
    }

    [Fact]
    public async Task StartDownloadAsync_WithEmptyInput_ShouldReturnFalseAndLogMessage()
    {
        var service = new DownloadService();
        var options = new DownloadOptions { Input = "" };
        var logs = new List<string>();

        var result = await service.StartDownloadAsync(options, logCallback: msg => logs.Add(msg));

        Assert.False(result);
        Assert.NotEmpty(logs);
        Assert.Contains(logs, l => l.Contains("Please enter a URL"));
    }

    [Fact]
    public async Task StartDownloadAsync_WithNonExistentExePath_ShouldReturnFalseAndLogMessage()
    {
        var service = new DownloadService();
        var options = new DownloadOptions
        {
            Input = "https://cdn.example.com/00000000-0000-4000-8000-000000000000/360p/video.m3u8",
            ExePath = @"C:\non_existent_path\fake_downloader.exe"
        };
        var logs = new List<string>();

        var result = await service.StartDownloadAsync(options, logCallback: msg => logs.Add(msg));

        Assert.False(result);
        Assert.NotEmpty(logs);
        Assert.Contains(logs, l => l.Contains("File not found") || l.Contains("Please download"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task StartProcessAsync_WithEmptyOrNullFileName_ShouldReturnFalseAndLogMessage(string? fileName)
    {
        var service = new DownloadService();
        var logs = new List<string>();

        var result = await service.StartProcessAsync(fileName!, "", logCallback: msg => logs.Add(msg));

        Assert.False(result);
        Assert.NotEmpty(logs);
        Assert.Contains(logs, l => l.Contains("Process target file path is required"));
    }

    [Fact]
    public async Task StartProcessAsync_WhenStopped_ReturnsFalseWithoutThrowing()
    {
        var service = new DownloadService();
        var task = service.StartProcessAsync("cmd.exe", "/c ping -n 30 127.0.0.1 > nul");
        await WaitUntilAsync(() => service.IsDownloading);

        service.StopDownload();

        Assert.False(await task);
        Assert.False(service.IsDownloading);
    }

    [Fact]
    public async Task StartProcessAsync_WhenAlreadyRunning_ShouldRejectSecondCall()
    {
        var service = new DownloadService();
        var task1 = service.StartProcessAsync("cmd.exe", "/c ping -n 30 127.0.0.1 > nul");
        await WaitUntilAsync(() => service.IsDownloading);

        var logs = new List<string>();
        var result2 = await service.StartProcessAsync("cmd.exe", "/c ping 127.0.0.1", logCallback: msg => logs.Add(msg));

        Assert.False(result2);
        Assert.Contains(logs, l => l.Contains("already in progress"));

        service.StopDownload();
        await task1;
    }

    [Fact]
    public async Task TwoInstances_CanRunConcurrentlyWithoutInterference_AndStopOneLeavesOtherRunning()
    {
        var service1 = new DownloadService();
        var service2 = new DownloadService();

        var task1 = service1.StartProcessAsync("cmd.exe", "/c ping -n 30 127.0.0.1 > nul");
        var task2 = service2.StartProcessAsync("cmd.exe", "/c ping -n 30 127.0.0.1 > nul");

        await WaitUntilAsync(() => service1.IsDownloading && service2.IsDownloading);

        Assert.True(service1.IsDownloading);
        Assert.True(service2.IsDownloading);

        service1.StopDownload();
        await WaitUntilAsync(() => !service1.IsDownloading);

        Assert.False(service1.IsDownloading);
        Assert.True(service2.IsDownloading);

        service2.StopDownload();
        await WaitUntilAsync(() => !service2.IsDownloading);

        Assert.False(await task1);
        Assert.False(await task2);
    }

    [Fact]
    public async Task StartProcessAsync_ShouldForwardChildStdoutToTheLogCallback()
    {
        var service = new DownloadService();
        var lines = new List<string>();

        var ok = await service.StartProcessAsync(
            "cmd.exe",
            "/c echo hello-from-child",
            message => { lock (lines) lines.Add(message); });

        Assert.True(ok);
        Assert.Contains(lines, l => l.Contains("hello-from-child"));
    }

    [Fact]
    public async Task StartProcessAsync_ShouldReportPercentagesToTheProgressCallback()
    {
        var service = new DownloadService();
        var reported = new List<int>();
        var progress = new System.Progress<DownloadProgress>(p => { lock (reported) reported.Add(p.Percent); });

        await service.StartProcessAsync(
            "cmd.exe",
            "/c echo working 40% && echo working 90%",
            logCallback: null,
            progressCallback: progress);

        // Progress<T> marshals asynchronously; give the callbacks a moment to land.
        await Task.Delay(300);
        lock (reported)
        {
            Assert.Contains(40, reported);
            Assert.Contains(90, reported);
        }
    }

    [Fact]
    public async Task StartProcessAsync_ShouldReportSizeSpeedAndTimeLeft_FromAnEngineProgressRow()
    {
        var service = new DownloadService();
        var reported = new List<DownloadProgress>();
        var progress = new System.Progress<DownloadProgress>(p => { lock (reported) reported.Add(p); });

        await service.StartProcessAsync(
            "cmd.exe",
            "/c echo Vid Kbps --- 7/1213 0.58% 4.42MB/765.13MB4.27MBps00:08:37",
            logCallback: null,
            progressCallback: progress);

        await Task.Delay(300);
        lock (reported)
        {
            var last = Assert.Single(reported);
            Assert.Equal(0, last.Percent);
            Assert.Equal("4.42MB", last.DownloadedSize);
            Assert.Equal("765.13MB", last.TotalSize);
            Assert.Equal("4.27MBps", last.Speed);
            Assert.Equal("00:08:37", last.TimeLeft);
        }
    }

    [Fact]
    public async Task StartProcessAsync_ShouldReportPercentages_WhenLinesDelimitedByCarriageReturnOnly()
    {
        var service = new DownloadService();
        var reported = new List<int>();
        var logs = new List<string>();
        var progress = new System.Progress<DownloadProgress>(p => { lock (reported) reported.Add(p.Percent); });

        var ok = await service.StartProcessAsync(
            "powershell.exe",
            "-NoProfile -Command \"[Console]::Write('segment 20%' + [char]13 + 'segment 80%' + [char]13)\"",
            logCallback: msg => { lock (logs) logs.Add(msg); },
            progressCallback: progress);

        Assert.True(ok);
        await Task.Delay(300);
        lock (reported)
        {
            Assert.Contains(20, reported);
            Assert.Contains(80, reported);
        }
    }

    [Fact]
    public async Task StartProcessAsync_ShouldKeepDrainingOutput_WhenLogCallbackThrows()
    {
        var service = new DownloadService();

        // ~220 KB of output: if the pump stops reading after the first consumer
        // exception, the child blocks on a full pipe and never exits.
        var run = service.StartProcessAsync(
            "powershell.exe",
            "-NoProfile -Command \"1..4000 | ForEach-Object { 'line ' + $_ + ' ' + ('x' * 40) }\"",
            logCallback: msg =>
            {
                if (msg.StartsWith("line ", StringComparison.Ordinal))
                    throw new InvalidOperationException("consumer failure");
            });

        var finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30)));
        Assert.Same(run, finished);
        Assert.True(await run);
    }

    [Fact]
    public async Task StartProcessAsync_ShouldNotWaitForEof_WhenGrandchildHoldsPipeOpen()
    {
        var service = new DownloadService();

        // cmd exits at once; the detached ping inherits the stdout pipe for ~25 s.
        var run = service.StartProcessAsync(
            "cmd.exe",
            "/c start /b ping -n 25 127.0.0.1",
            logCallback: _ => { });

        var finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(15)));
        Assert.Same(run, finished);
        Assert.True(await run);
    }

    [Fact]
    public async Task StartProcessAsync_ShouldReportPercentages_WhenLinesDelimitedByProgressEtaPattern()
    {
        var service = new DownloadService();
        var reported = new List<int>();
        var logs = new List<string>();
        var progress = new System.Progress<DownloadProgress>(p => { lock (reported) reported.Add(p.Percent); });

        var ok = await service.StartProcessAsync(
            "powershell.exe",
            "-NoProfile -Command \"[Console]::Write('Vid 15% --:--:--Vid 75% 00:01:23')\"",
            logCallback: msg => { lock (logs) logs.Add(msg); },
            progressCallback: progress);

        Assert.True(ok);
        await Task.Delay(300);
        lock (reported)
        {
            Assert.Contains(15, reported);
            Assert.Contains(75, reported);
        }
    }

    [Fact]
    public async Task EngineRun_WhenLastVideoFrameIsShortButEngineReportedDone_IsSuccess()
    {
        // Redirected output can drop the final 95/95 frame. The engine's own "Done"
        // record proves the merge ran; treating the run as failed makes the retry loop
        // re-merge into "<name>.copy.mp4", leaving two identical files.
        var service = new DownloadService();
        var script = "[Console]::Write('Vid 1920x1080 | 4404 Kbps ------------------------------ 94/95 98.95% 00:00:05' + [char]13);"
            + "[Console]::Write([Environment]::NewLine + '13:17:27.699 INFO : ffmpeg merging...' + [Environment]::NewLine"
            + " + '13:17:29.601 INFO : Vid 1920x1080 | 4404 Kbps Processing completed' + [Environment]::NewLine"
            + " + '13:17:29.603 INFO : Done' + [Environment]::NewLine)";
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -Command \"{script}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        var result = await service.StartTrackedProcessWithOutcomeAsync(psi, _ => { }, null, default);

        Assert.True(result.Success);
        Assert.False(result.Incomplete);
    }

    private static System.Diagnostics.ProcessStartInfo EngineOutputPsi(string streamRow)
    {
        // Selected stream row, then a 403 record, then a pause longer than the test needs:
        // an engine kill shows up as a cancelled run, a left-alone engine as a finished one.
        var script = "[Console]::Write('15:54:10.161 INFO : Selected streams:' + [Environment]::NewLine"
            + $" + '15:54:10.162 INFO :' + [Environment]::NewLine + '{streamRow}' + [Environment]::NewLine"
            + " + '15:55:05.975 WARN : Response status code does not indicate success: 403 (Forbidden).' + [Environment]::NewLine);"
            + "Start-Sleep -Milliseconds 1500";
        return new System.Diagnostics.ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -Command \"{script}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
    }

    [Fact]
    public async Task EngineRun_When403HitsAnEncryptedStream_KeepsTheEngineRunningAndSkipsTheFallback()
    {
        // The browser-TLS fallback cannot decrypt, so killing the engine on a 403 only throws
        // away the engine's own per-segment retries, which recover a transient 403.
        var service = new DownloadService();

        var result = await service.StartTrackedProcessWithOutcomeAsync(
            EngineOutputPsi("Vid *AES_128 1920x1080 | 4404 Kbps | avc1.640028,mp4a.40.2 | 95 Segments"),
            _ => { }, null, default, stopOnHttpBlocked: true);

        Assert.Equal(ConsoleOutputParser.EngineOutcome.FatalError, result.Outcome);
    }

    [Fact]
    public async Task EngineRun_When403HitsAPlainStream_StillStopsForTheFallback()
    {
        var service = new DownloadService();

        var result = await service.StartTrackedProcessWithOutcomeAsync(
            EngineOutputPsi("Vid 1920x1080 | 4404 Kbps | avc1.640028,mp4a.40.2 | 95 Segments"),
            _ => { }, null, default, stopOnHttpBlocked: true);

        Assert.Equal(ConsoleOutputParser.EngineOutcome.HttpBlocked, result.Outcome);
    }

    [Fact]
    public async Task EngineRun_WhenLastVideoFrameIsShortAndNoDoneRecord_IsStillIncomplete()
    {
        var service = new DownloadService();
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -Command \"[Console]::Write('Vid 1920x1080 | 4404 Kbps ------------------------------ 94/95 98.95% 00:00:05' + [char]13)\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        var result = await service.StartTrackedProcessWithOutcomeAsync(psi, _ => { }, null, default);

        Assert.False(result.Success);
        Assert.True(result.Incomplete);
    }

    [Fact]
    public async Task StartProcessAsync_ShouldReportNonZeroExitCodeInTheLog()
    {
        var service = new DownloadService();
        var lines = new List<string>();

        var ok = await service.StartProcessAsync(
            "cmd.exe",
            "/c exit 3",
            message => { lock (lines) lines.Add(message); });

        Assert.False(ok);
        Assert.Contains(lines, l => l.Contains("3"));
    }

    [Fact]
    public async Task StartProcessAsync_ShouldSuppressAlternatingWarnBursts()
    {
        // Real ffmpeg merge-phase shape: two warning variants alternating per bad
        // packet, many times in quick succession. The burst window slides with every
        // suppressed member, so a sustained storm stays collapsed: one visible
        // representative per shape plus one merged suppression note.
        var service = new DownloadService();
        var lines = new List<string>();

        var script = new System.Text.StringBuilder("@echo off\r\n");
        for (var i = 0; i < 60; i++)
        {
            script.Append("echo 23:43:25.")
                .AppendFormat("{0:D3}", i * 3 % 1000)
                .Append(" WARN : [in#0/mpegts @ 00000278ca1d5dc0] Packet corrupt (stream = 0, dts = ")
                .Append(i * 540540).Append(").\r\n");
            script.Append("echo 23:43:25.")
                .AppendFormat("{0:D3}", (i * 3 + 1) % 1000)
                .Append(" WARN : [in#0/mpegts @ 00000278ca1d5c40] corrupt input packet in stream 0\r\n");
        }

        var bat = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "nre_burst_" + Guid.NewGuid().ToString("N")[..8] + ".bat");
        System.IO.File.WriteAllText(bat, script.ToString());

        try
        {
            await service.StartProcessAsync(bat, string.Empty,
                message => { lock (lines) lines.Add(message); });

            lock (lines)
            {
                var corrupt = lines.FindAll(l => l.Contains("corrupt")).Count;
                var suppressed = lines.FindAll(l => l.Contains("similar messages suppressed")).Count;

                // 120 raw records: the two shape representatives survive, the rest is
                // flushed as a single merged note (cmd.exe echo pacing can straddle a
                // window boundary, so allow one extra representative/note).
                Assert.True(corrupt <= 4,
                    $"expected the burst to be collapsed, got {corrupt} raw lines and {suppressed} suppress notes");
                Assert.InRange(suppressed, 1, 2);
            }
        }
        finally
        {
            try { System.IO.File.Delete(bat); } catch { }
        }
    }

    [Fact]
    public async Task ABatchOrTheCloudflareScript_IsReadAsUtf8()
    {
        var text = "Save Name: \u0e17\u0e14\u0e2a\u0e2d\u0e1a [\u2588\u2591].mp4";
        var lines = await RunBatAsync("type out.txt", ("out.txt", text + "\r\n"));

        Assert.Contains(text, lines);
    }

    [Fact]
    public async Task ProgressBarsThatComeOneByOne_AreThrottledInTheLog()
    {
        // The Cloudflare script writes "\r" and one bar per segment, each in its own write.
        var percents = new List<double>();
        var files = new List<(string, string)>();
        var script = new System.Text.StringBuilder();
        for (var i = 1; i <= 40; i++)
        {
            files.Add(($"{i}.txt", $"\r\u001b[2m19:21:34.{i:D3}\u001b[0m \u001b[4m\u001b[92mINFO\u001b[0m  : Downloading [\u2591] {i}/40 ({i * 2.5:F1}%)"));
            script.Append("type ").Append(i).Append(".txt\r\n");
        }
        files.Add(("end.txt", "\n19:21:40.000 ERROR : Segment 3 failed after 5 attempts.\n"));

        var lines = await RunBatAsync(script + "type end.txt", [.. files], new InlineProgress(p => { lock (percents) percents.Add(p.Percent); }));

        var bars = lines.FindAll(l => l.Contains("Downloading [")).Count;
        Assert.True(bars is >= 1 and < 20, $"40 bars gave {bars} log lines");
        Assert.Contains(lines, l => l.EndsWith("Segment 3 failed after 5 attempts.")); // a real record always shows
        lock (percents) Assert.Contains(100, percents);
    }

    private sealed class InlineProgress(Action<DownloadProgress> report) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => report(value);
    }

    private static Task<List<string>> RunBatAsync(string script, params (string Name, string Text)[] files) =>
        RunBatAsync(script, files, null);

    private static async Task<List<string>> RunBatAsync(string script, (string Name, string Text)[] files, IProgress<DownloadProgress>? progress)
    {
        var dir = System.IO.Directory.CreateTempSubdirectory("nre_out_").FullName;
        try
        {
            foreach (var (name, text) in files)
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, name), text);
            var bat = System.IO.Path.Combine(dir, "run.bat");
            System.IO.File.WriteAllText(bat, $"@echo off\r\ncd /d \"{dir}\"\r\n{script}\r\n");

            var lines = new List<string>();
            await new DownloadService().StartProcessAsync(bat, string.Empty,
                message => { lock (lines) lines.Add(message); }, progress);
            lock (lines) return [.. lines];
        }
        finally
        {
            try { System.IO.Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public async Task StartProcessAsync_ShouldNotSuppressFailureSignatures()
    {
        // 404 warnings must always reach the log — they feed the CF-fallback logic.
        var service = new DownloadService();
        var lines = new List<string>();

        await service.StartProcessAsync(
            "cmd.exe",
            "/c echo 22:29:53.044 WARN : Response status code does not indicate success: 404 (Not Found). && echo 22:29:53.046 WARN : Response status code does not indicate success: 404 (Not Found).",
            message => { lock (lines) lines.Add(message); });

        lock (lines)
        {
            Assert.Equal(2, lines.FindAll(l => l.Contains("404")).Count);
        }
    }

    [Fact]
    public async Task StartProcessWithExitCodeAsync_WhenCancellationTokenCancelled_ReturnsMinusOneAndStops()
    {
        var service = new DownloadService();
        using var cts = new System.Threading.CancellationTokenSource();
        var task = service.StartProcessWithExitCodeAsync("cmd.exe", "/c ping -n 30 127.0.0.1 > nul", cancellationToken: cts.Token);
        await WaitUntilAsync(() => service.IsDownloading);

        cts.Cancel();

        var exitCode = await task;
        Assert.Equal(-1, exitCode);
        Assert.False(service.IsDownloading);
    }

    [Fact]
    public async Task StartProcessWithExitCodeAsync_WhenStopped_TerminatesProcessAndReturnsMinusOne()
    {
        var service = new DownloadService();
        var task = service.StartProcessWithExitCodeAsync("cmd.exe", "/c ping -n 30 127.0.0.1 > nul");
        await WaitUntilAsync(() => service.IsDownloading);

        service.StopDownload();

        var exitCode = await task;
        Assert.Equal(-1, exitCode);
        Assert.False(service.IsDownloading);
    }

    [Fact]
    public void CreateRetrySaveName_ShouldBeStableAndUseUrlFileName()
    {
        var started = new System.DateTime(2026, 9, 28, 11, 50, 28);

        var name = DownloadService.CreateRetrySaveName(
            "https://example.test/path/index.txt?t=token", started);

        Assert.Equal("index_2026-09-28_11-50-28", name);
    }

    [Fact]
    public void SummaryOf_WhenFewMissing_ShouldListAll()
    {
        var summary = DownloadService.SummaryOf(new[] { 1, 2, 5 });
        Assert.Equal("1, 2, 5", summary);
    }

    [Fact]
    public void SummaryOf_WhenManyMissing_ShouldTruncateWithEllipsis()
    {
        var summary = DownloadService.SummaryOf(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });
        Assert.Equal("0, 1, 2, 3, 4, 5, 6, 7, …", summary);
    }

    [Fact]
    public void TryMergePartialSegments_WhenSegmentsPresent_CallsMergeRunnerAndReturnsPath()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_merge_" + System.Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var tmp = System.IO.Path.Combine(root, "tmp");
            var task = System.IO.Path.Combine(tmp, "my_video");
            var segs = System.IO.Path.Combine(task, "0____");
            System.IO.Directory.CreateDirectory(segs);
            System.IO.File.WriteAllText(System.IO.Path.Combine(task, "raw.m3u8"), "#EXTINF:6,\nseg0.ts\n#EXTINF:6,\nseg1.ts\n");
            System.IO.File.WriteAllText(System.IO.Path.Combine(segs, "0000.ts"), "dummy0");
            System.IO.File.WriteAllText(System.IO.Path.Combine(segs, "0001.ts"), "dummy1");

            var options = new DownloadOptions
            {
                TmpDir = tmp,
                SaveDir = root,
                SaveName = "my_video",
                AllowMissingSegments = true
            };

            var logs = new List<string>();
            string? capturedConcat = null;
            string? capturedOutput = null;

            var result = DownloadService.TryMergePartialSegments(
                options,
                msg => logs.Add(msg),
                (concatList, outPath) =>
                {
                    capturedConcat = concatList;
                    capturedOutput = outPath;
                    return true;
                });

            Assert.NotNull(result);
            Assert.Equal(System.IO.Path.Combine(root, "my_video.mp4"), result);
            Assert.Contains(logs, l => l.Contains("Segment audit: 2/2 segments"));
        }
        finally
        {
            try { System.IO.Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TryMergePartialSegments_WhenNoSegments_ReturnsNullAndLogs()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_merge_empty_" + System.Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var tmp = System.IO.Path.Combine(root, "tmp");
            var task = System.IO.Path.Combine(tmp, "job1");
            var segs = System.IO.Path.Combine(task, "0____");
            System.IO.Directory.CreateDirectory(segs);
            System.IO.File.WriteAllText(System.IO.Path.Combine(task, "raw.m3u8"), "#EXTINF:6,\nseg0.ts\n");

            var options = new DownloadOptions
            {
                TmpDir = tmp,
                SaveDir = root,
                SaveName = "job1",
                AllowMissingSegments = true
            };

            var logs = new List<string>();
            var result = DownloadService.TryMergePartialSegments(
                options,
                msg => logs.Add(msg),
                (_, _) => true);

            Assert.Null(result);
            Assert.Contains(logs, l => l.Contains("No downloaded segments found"));
        }
        finally
        {
            try { System.IO.Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task StartDownloadAsync_WhenAllowMissingSegments_DisablesDelAfterDone()
    {
        var dummyExe = System.IO.Path.GetTempFileName();
        try
        {
            var service = new DownloadService();
            var options = new DownloadOptions
            {
                Input = "https://example.test/stream.m3u8",
                ExePath = dummyExe,
                AllowMissingSegments = true,
                DelAfterDone = true
            };
            var logs = new List<string>();

            await service.StartDownloadAsync(options, logCallback: msg => logs.Add(msg));

            Assert.False(options.DelAfterDone);
            Assert.Contains(logs, l => l.Contains("Temporary segment cleanup disabled for failure recovery."));
        }
        finally
        {
            try { System.IO.File.Delete(dummyExe); } catch { }
        }
    }

    [Fact]
    public async Task StartDownloadAsync_WhenCancelled_DoesNotAttemptPartialMergeAndReturnsFalse()
    {
        var dummyExe = System.IO.Path.GetTempFileName();
        try
        {
            var service = new DownloadService();
            var options = new DownloadOptions
            {
                Input = "https://example.test/stream.m3u8",
                ExePath = dummyExe,
                AllowMissingSegments = true
            };
            var logs = new List<string>();
            using var cts = new System.Threading.CancellationTokenSource();
            cts.Cancel(); // Pre-cancel

            var result = await service.StartDownloadAsync(options, logCallback: msg => logs.Add(msg), cancellationToken: cts.Token);

            Assert.False(result);
            Assert.DoesNotContain(logs, l => l.Contains("Partial merge finished"));
        }
        finally
        {
            try { System.IO.File.Delete(dummyExe); } catch { }
        }
    }

    [Fact]
    public async Task TryCfFallbackAsync_WhenScriptMissing_ReturnsFalseAndLogsMessage()
    {
        try
        {
            DownloadService.ScriptPathFinder = _ => null;
            var service = new DownloadService();
            var logs = new List<string>();
            var options = new DownloadOptions { Input = "https://example.test/stream.m3u8" };

            var result = await service.TryCfFallbackAsync(options, msg => logs.Add(msg), null, default);

            Assert.False(result);
            Assert.Contains(logs, l => l.Contains("m3u8_cf_bypass.py not found"));
        }
        finally
        {
            DownloadService.ScriptPathFinder = null;
        }
    }

    [Fact]
    public async Task TryCfFallbackAsync_WhenPythonMissing_ReturnsFalseAndLogsMessage()
    {
        try
        {
            DownloadService.ScriptPathFinder = _ => @"C:\fake\m3u8_cf_bypass.py";
            DownloadService.PythonExecutableFinder = () => null;
            var service = new DownloadService();
            var logs = new List<string>();
            var options = new DownloadOptions { Input = "https://example.test/stream.m3u8" };

            var result = await service.TryCfFallbackAsync(options, msg => logs.Add(msg), null, default);

            Assert.False(result);
            Assert.Contains(logs, l => l.Contains("No Python with curl_cffi found"));
        }
        finally
        {
            DownloadService.ScriptPathFinder = null;
            DownloadService.PythonExecutableFinder = null;
        }
    }

    [Fact]
    public async Task TryCfFallbackAsync_WhenPythonAndScriptFound_BuildsArgumentsAndInvokesRunner()
    {
        try
        {
            DownloadService.ScriptPathFinder = _ => @"C:\tools\m3u8_cf_bypass.py";
            DownloadService.PythonExecutableFinder = () => "python";
            var service = new DownloadService();
            var logs = new List<string>();
            var options = new DownloadOptions
            {
                Input = "https://example.test/stream.m3u8",
                SaveDir = @"C:\output",
                SaveName = "video_title",
                CfReferer = "https://custom.referer.com/",
                CfCookie = "session_cookie=abc",
                CfImpersonate = "chrome124",
                CfKeepSegments = true,
                ThreadCount = 16
            };

            System.Diagnostics.ProcessStartInfo? capturedPsi = null;
            var result = await service.TryCfFallbackAsync(
                options,
                msg => logs.Add(msg),
                null,
                default,
                customRunner: psi =>
                {
                    capturedPsi = psi;
                    return Task.FromResult(true);
                });

            Assert.True(result);
            Assert.NotNull(capturedPsi);
            Assert.Equal("python", capturedPsi.FileName);
            Assert.Equal("1", capturedPsi.Environment["PYTHONUTF8"]);
            Assert.Contains(@"C:\tools\m3u8_cf_bypass.py", capturedPsi.ArgumentList);
            Assert.Contains("https://example.test/stream.m3u8", capturedPsi.ArgumentList);
            Assert.Contains("--referer", capturedPsi.ArgumentList);
            Assert.Contains("https://custom.referer.com/", capturedPsi.ArgumentList);
            Assert.Contains("-o", capturedPsi.ArgumentList);
            Assert.Contains("video_title.mp4", capturedPsi.ArgumentList);
            Assert.Contains("--work-dir", capturedPsi.ArgumentList);
            Assert.Contains(@"C:\output", capturedPsi.ArgumentList);
            Assert.Contains("--impersonate", capturedPsi.ArgumentList);
            Assert.Contains("chrome124", capturedPsi.ArgumentList);
            Assert.Contains("--thread-count", capturedPsi.ArgumentList);
            Assert.Contains("16", capturedPsi.ArgumentList);
            Assert.Contains("--cookie", capturedPsi.ArgumentList);
            Assert.Contains("session_cookie=abc", capturedPsi.ArgumentList);
            Assert.Contains("--keep-segs", capturedPsi.ArgumentList);
        }
        finally
        {
            DownloadService.ScriptPathFinder = null;
            DownloadService.PythonExecutableFinder = null;
        }
    }

    [Fact]
    public async Task StartDownloadAsync_WhenHttpBlockedAndAutoCfFallbackTrue_BreaksRetryEarlyAndAttemptsFallback()
    {
        var dummyExe = System.IO.Path.GetTempFileName();
        try
        {
            DownloadService.ScriptPathFinder = _ => @"C:\tools\m3u8_cf_bypass.py";
            DownloadService.PythonExecutableFinder = () => "python";

            var service = new DownloadService();
            var engineAttempts = 0;
            var fallbackAttempts = 0;

            service.EngineProcessRunner = (psi, log, prog, ct, stopOnHttpBlocked) =>
            {
                engineAttempts++;
                Assert.True(stopOnHttpBlocked);
                return Task.FromResult(new DownloadService.EngineRunResult(
                    Success: false,
                    Outcome: ConsoleOutputParser.EngineOutcome.HttpBlocked));
            };

            service.FallbackProcessRunner = psi =>
            {
                fallbackAttempts++;
                return Task.FromResult(true);
            };

            var options = new DownloadOptions
            {
                Input = "https://example.test/cf_stream.m3u8",
                ExePath = dummyExe,
                AutoRetryCount = 4,
                AutoCfFallback = true
            };
            var logs = new List<string>();

            var result = await service.StartDownloadAsync(options, logCallback: msg => logs.Add(msg));

            Assert.True(result);
            Assert.Equal(1, engineAttempts); // Broke early on HttpBlocked instead of repeating 5 attempts!
            Assert.Equal(1, fallbackAttempts);
            Assert.Contains(logs, l => l.Contains("Cloudflare bypass path"));
        }
        finally
        {
            DownloadService.ScriptPathFinder = null;
            DownloadService.PythonExecutableFinder = null;
            try { System.IO.File.Delete(dummyExe); } catch { }
        }
    }

    [Fact]
    public async Task StartDownloadAsync_WhenEngineSucceeds_DoesNotAttemptCfFallback()
    {
        var dummyExe = System.IO.Path.GetTempFileName();
        try
        {
            var service = new DownloadService();
            var fallbackCalled = false;

            service.EngineProcessRunner = (psi, log, prog, ct, stopOnHttpBlocked) =>
            {
                return Task.FromResult(new DownloadService.EngineRunResult(
                    Success: true,
                    Outcome: ConsoleOutputParser.EngineOutcome.None));
            };

            service.FallbackProcessRunner = psi =>
            {
                fallbackCalled = true;
                return Task.FromResult(true);
            };

            var options = new DownloadOptions
            {
                Input = "https://example.test/stream.m3u8",
                ExePath = dummyExe,
                AutoCfFallback = true
            };

            var result = await service.StartDownloadAsync(options);

            Assert.True(result);
            Assert.False(fallbackCalled);
        }
        finally
        {
            try { System.IO.File.Delete(dummyExe); } catch { }
        }
    }

    [Fact]
    public async Task StartDownloadAsync_WhenSuccessAndDelAfterDoneRequested_CleansUpTempDirectory()
    {
        var dummyExe = System.IO.Path.GetTempFileName();
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_cleanup_" + System.Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var tmpRoot = System.IO.Path.Combine(root, "tmp");
            var taskDir = System.IO.Path.Combine(tmpRoot, "job1");
            System.IO.Directory.CreateDirectory(taskDir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(taskDir, "raw.m3u8"), "#EXTM3U");
            // A user-chosen Temp Dir may hold unrelated files; cleanup must not touch them.
            var bystander = System.IO.Path.Combine(tmpRoot, "keep.txt");
            System.IO.File.WriteAllText(bystander, "keep");

            var service = new DownloadService();
            service.EngineProcessRunner = (psi, log, prog, ct, stopOnHttpBlocked) =>
            {
                return Task.FromResult(new DownloadService.EngineRunResult(
                    Success: true,
                    Outcome: ConsoleOutputParser.EngineOutcome.None));
            };

            var options = new DownloadOptions
            {
                Input = "https://example.test/stream.m3u8",
                ExePath = dummyExe,
                TmpDir = tmpRoot,
                SaveDir = root,
                SaveName = "job1",
                DelAfterDone = true,
                AllowMissingSegments = true // Causes DelAfterDone to be deferred for recovery
            };
            var logs = new List<string>();

            var result = await service.StartDownloadAsync(options, logCallback: msg => logs.Add(msg));

            Assert.True(result);
            Assert.False(System.IO.Directory.Exists(taskDir));
            Assert.True(System.IO.File.Exists(bystander));
            Assert.Contains(logs, l => l.Contains("Cleaned temporary task directory"));
        }
        finally
        {
            try { System.IO.File.Delete(dummyExe); } catch { }
            try { System.IO.Directory.Delete(root, recursive: true); } catch { }
        }
    }

    // The engine keeps the parts and writes no file in the first two cases, so they are the whole download.
    [Theory]
    [InlineData("Recording", false, false, true)]
    [InlineData("", true, false, true)]
    [InlineData("Recording", false, true, false)]
    [InlineData("", false, false, false)]
    public async Task StartDownloadAsync_WhenTheEngineMergedNothing_KeepsThePartsDespiteDelAfterDone(
        string liveColumn, bool skipMerge, bool mergeWhileRecording, bool partsKept)
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_parts_" + System.Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var taskDir = System.IO.Path.Combine(root, "tmp", "job1");
            var part = System.IO.Path.Combine(taskDir, "0____", "0000000001_514.ts");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(part)!);
            System.IO.File.WriteAllText(System.IO.Path.Combine(taskDir, "raw.m3u8"), "#EXTM3U");
            System.IO.File.WriteAllText(part, "part");
            // Prints the rows of engine 0.6.0: only a live recording has the Recording/Waiting column.
            var engine = System.IO.Path.Combine(root, "engine.cmd");
            System.IO.File.WriteAllText(engine,
                $"@echo Vid Kbps 00m08s/00m08s 514.06KB 4/4 {liveColumn} 100%% -\r\n@echo 07:29:13.491 INFO : Done\r\n");

            var service = new DownloadService();
            var result = await service.StartDownloadAsync(new DownloadOptions
            {
                Input = "https://example.test/stream.m3u8",
                ExePath = engine,
                TmpDir = System.IO.Path.Combine(root, "tmp"),
                SaveDir = root,
                SaveName = "job1",
                DelAfterDone = true,
                AutoRetryCount = 3,
                SkipMerge = skipMerge,
                LiveRealTimeMerge = mergeWhileRecording
            });

            Assert.True(result);
            Assert.Equal(partsKept, System.IO.File.Exists(part));
            Assert.Equal(partsKept ? taskDir : null, service.PartsDir);
        }
        finally
        {
            try { System.IO.Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private sealed class Reports : List<DownloadProgress>, System.IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => Add(value);
    }

    // The engine redraws one row per track. Each row was shown as the progress of the whole job, so
    // the bar jumped between the tracks up to eight times a second. Rows captured from engine 0.6.0.
    [Fact]
    public async Task StartDownloadAsync_WithSeveralTracks_ReportsOneProgressThatOnlyGrows()
    {
        const string rows = """
            23:55:40.100 INFO : Loading URL: https://cdn.example.com/S01E05%20a.mpd
            Vid 1280x720 | 2500 Kbps | 25 ------------------------------  0/25 0.00% - 0.00Bps --:--:--
            Aud 128 Kbps | eng | 1CH      ------------------------------ 0/100 0.00% -    -    --:--:--
            Aud 128 Kbps | jpn | 1CH      ------------------------------ 0/100 0.00% -    -    --:--:--
            Vid 1280x720 | 2500 Kbps | 25 ------------------------------ 13/25 52.00%     2.70MB/7.51MB 1.63MBps  00:00:02
            Aud 128 Kbps | eng | 1CH      ------------------------------ 0/100 0.00% -    -    --:--:--
            Aud 128 Kbps | jpn | 1CH      ------------------------------ 0/100 0.00% -    -    --:--:--
            23:55:50.100 WARN : 503 (Service Unavailable) https://cdn.example.com/S01E05%20a/7.m4s (1/10)
            Vid 1280x720 | 2500 Kbps | 25 Merging              ------------------------------  12.47% 943.36KB/7.39MB - 00:00:00
            Aud 128 Kbps | eng | 1CH                           ------------------------------ 0/100 0.00% -    -    --:--:--
            Vid 1280x720 | 2500 Kbps | 25 Processing completed ------------------------------      100.00%            7.39MB     -     00:00:00
            Aud 128 Kbps | eng | 1CH                           ------------------------------ 13/25 52.00% 191.46KB/368.19KB 95.95KBps 00:00:02
            Aud 128 Kbps | jpn | 1CH                           ------------------------------  0/100 0.00%                 -     -     --:--:--
            Vid 1280x720 | 2500 Kbps | 25 Processing completed ------------------------------ 100.00%   7.39MB - 00:00:00
            Aud 128 Kbps | eng | 1CH Processing completed      ------------------------------ 100.00% 383.71KB - 00:00:00
            Aud 128 Kbps | jpn | 1CH Merging                   ------------------------------  12.47% 47.88KB/384.01KB - 00:00:00
            Aud 128 Kbps | jpn | 1CH Processing completed      ------------------------------ 100.00% 384.01KB - 00:00:00
            23:56:01.808 INFO : Done

            """;
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_tracks_" + System.Guid.NewGuid().ToString("N")[..8]);
        try
        {
            System.IO.Directory.CreateDirectory(root);
            System.IO.File.WriteAllText(System.IO.Path.Combine(root, "rows.txt"), rows);
            var engine = System.IO.Path.Combine(root, "engine.cmd");
            System.IO.File.WriteAllText(engine, "@type \"%~dp0rows.txt\"\r\n");
            var reports = new Reports();

            Assert.True(await new DownloadService().StartDownloadAsync(new DownloadOptions
            {
                Input = "https://example.test/stream.mpd",
                ExePath = engine,
                TmpDir = System.IO.Path.Combine(root, "tmp"),
                SaveDir = root,
                SaveName = "job1"
            }, reports));

            // The tracks count by their bit rate: the video is 2500 of 2756 Kbps.
            Assert.Equal([0, 47, 90, 93, 95, 100], reports.Select(report => report.Percent).Distinct());
            Assert.Equal(reports.Select(report => report.Percent).Order(), reports.Select(report => report.Percent));
            Assert.Contains(new DownloadProgress(93, "7.58MB", "7.75MB", "95.95KBps", "00:00:02"), reports);
        }
        finally
        {
            System.IO.Directory.Delete(root, recursive: true);
        }
    }

    // Records of engine 0.6.0, which exits with 1. It starts to mux only when every track is saved, so
    // the download is done: WebM tracks it cannot read, and an ffmpeg that failed. The last two rows are
    // a download that failed, and a mux that worked.
    [Theory]
    [InlineData("23:43:53.752 WARN : Muxing to X.MUX.mp4|23:43:53.752 ERROR: Muxing Processing failed", 1, true, true)]
    [InlineData("Unhandled exception: System.ArgumentException|   at N_m3u8DL_RE.Util.MergeUtil.^<MuxInputsAsync^>d__13.MoveNext() + 0x11f9", 1, true, true)]
    [InlineData("23:43:54.040 WARN : Muxing to X.MUX.mkv|23:43:54.114 ERROR: Failed", 1, true, true)]
    [InlineData("23:43:54.114 ERROR: Failed", 1, false, false)]
    [InlineData("23:42:28.335 WARN : Muxing to X.MUX.mp4|23:42:28.414 INFO : Done", 0, true, false)]
    public async Task StartDownloadAsync_WhenOnlyTheMuxFailed_IsSavedAndDoesNotRunAgain(
        string records, int exitCode, bool saved, bool muxFailed)
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_mux_" + System.Guid.NewGuid().ToString("N")[..8]);
        try
        {
            System.IO.Directory.CreateDirectory(root);
            var runs = System.IO.Path.Combine(root, "runs.txt");
            var engine = System.IO.Path.Combine(root, "engine.cmd");
            System.IO.File.WriteAllText(engine, $"@echo run>>\"{runs}\"\r\n"
                + string.Concat(records.Split('|').Select(record => $"@echo {record}\r\n")) + $"@exit {exitCode}\r\n");

            var service = new DownloadService();
            var result = await service.StartDownloadAsync(new DownloadOptions
            {
                Input = "https://example.test/stream.mpd",
                ExePath = engine,
                TmpDir = System.IO.Path.Combine(root, "tmp"),
                SaveDir = root,
                SaveName = "job1",
                MuxAfterDone = true,
                MuxFormat = "mp4",
                AutoRetryCount = saved ? 1 : 0
            });

            Assert.Equal(saved, result);
            Assert.Equal(muxFailed, service.MuxFailed);
            Assert.Single(System.IO.File.ReadAllLines(runs));
        }
        finally
        {
            System.IO.Directory.Delete(root, recursive: true);
        }
    }

    // An engine that prints what its log level allows. The level the user picked decides what the log
    // shows, never whether the download counts as saved.
    [Theory]
    [InlineData("INFO", true, true)]
    [InlineData("WARN", true, true)]
    [InlineData("ERROR", false, true)]
    [InlineData("OFF", false, false)]
    public async Task StartDownloadAsync_WhenOnlyTheMuxFailed_IsSavedAtEveryLogLevel(string level, bool showsWarnings, bool showsErrors)
    {
        var root = System.IO.Directory.CreateTempSubdirectory("test_mux_level_").FullName;
        try
        {
            var runs = System.IO.Path.Combine(root, "runs.txt");
            var engine = System.IO.Path.Combine(root, "engine.cmd");
            System.IO.File.WriteAllText(engine, $"""
                @echo off
                echo run>>"{runs}"
                echo %* | findstr /c:"--log-level OFF" >nul && exit 1
                echo %* | findstr /c:"--log-level ERROR" >nul || echo 23:43:53.752 WARN : Muxing to X.MUX.mp4
                echo 23:43:53.752 ERROR: Muxing Processing failed
                exit 1
                """.ReplaceLineEndings("\r\n"));
            var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var service = new DownloadService();

            Assert.True(await service.StartDownloadAsync(new DownloadOptions
            {
                Input = "https://example.test/stream.mpd",
                ExePath = engine,
                TmpDir = System.IO.Path.Combine(root, "tmp"),
                SaveDir = root,
                SaveName = "job1",
                MuxAfterDone = true,
                MuxFormat = "mp4",
                LogLevel = level,
                AutoRetryCount = 1
            }, logCallback: log.Enqueue));

            Assert.True(service.MuxFailed);
            Assert.Single(System.IO.File.ReadAllLines(runs));
            Assert.Equal(showsWarnings, log.Any(line => line.Contains("Muxing to X.MUX.mp4")));
            Assert.Equal(showsErrors, log.Any(line => line.Contains("Muxing Processing failed")));
        }
        finally
        {
            System.IO.Directory.Delete(root, recursive: true);
        }
    }

    // The last progress frame often gets lost, and the closing "Done" is an INFO record.
    [Theory]
    [InlineData("INFO")]
    [InlineData("WARN")]
    [InlineData("ERROR")]
    [InlineData("OFF")]
    public async Task StartDownloadAsync_WhenTheLastFrameIsLost_IsCompleteAtEveryLogLevel(string level)
    {
        var root = System.IO.Directory.CreateTempSubdirectory("test_done_level_").FullName;
        try
        {
            var engine = System.IO.Path.Combine(root, "engine.cmd");
            System.IO.File.WriteAllText(engine, """
                @echo off
                echo Vid 320x180 ^| 200 Kbps ^| 15 --- 2/3 66.67%% 0.10MB/0.13MB 1.00MBps 00:00:01
                echo %* | findstr /c:"--log-level OFF" /c:"--log-level ERROR" >nul || echo 23:43:53.752 WARN : Muxing to X.MUX.mp4
                echo %* | findstr /c:"--log-level OFF" /c:"--log-level ERROR" /c:"--log-level WARN" >nul || echo 23:43:53.990 INFO : Done
                exit 0
                """.ReplaceLineEndings("\r\n"));
            var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var service = new DownloadService();

            Assert.True(await service.StartDownloadAsync(new DownloadOptions
            {
                Input = "https://example.test/stream.mpd",
                ExePath = engine,
                TmpDir = System.IO.Path.Combine(root, "tmp"),
                SaveDir = root,
                SaveName = "job1",
                MuxAfterDone = true,
                MuxFormat = "mp4",
                LogLevel = level,
                AutoRetryCount = 0
            }, logCallback: log.Enqueue));

            Assert.False(service.MuxFailed);
            Assert.Equal(level == "INFO", log.Any(line => line.EndsWith("INFO : Done")));
        }
        finally
        {
            System.IO.Directory.Delete(root, recursive: true);
        }
    }

    // The parts of the first run are still on the disk, so a retry goes on from there.
    [Fact]
    public async Task StartDownloadAsync_ARetryDoesNotMoveTheBarBack()
    {
        var root = System.IO.Directory.CreateTempSubdirectory("test_retry_bar_").FullName;
        try
        {
            var engine = System.IO.Path.Combine(root, "engine.cmd");
            System.IO.File.WriteAllText(engine, $"""
                @echo off
                if exist "{root}\second" goto second
                echo.>"{root}\second"
                echo Vid 640x360 ^| 900 Kbps ^| 25 --- 9/10 90.00%% 9.00MB/10.00MB 1.00MBps 00:00:01
                echo 23:43:54.114 ERROR: Failed
                exit 1
                :second
                echo Vid 640x360 ^| 900 Kbps ^| 25 --- 0/10 0.00%% - 0.00Bps --:--:--
                echo Vid 640x360 ^| 900 Kbps ^| 25 --- 10/10 100.00%% 10.00MB/10.00MB 1.00MBps 00:00:00
                echo 23:43:55.114 INFO : Done
                """.ReplaceLineEndings("\r\n"));
            var reports = new Reports();

            Assert.True(await new DownloadService().StartDownloadAsync(new DownloadOptions
            {
                Input = "https://example.test/stream.mpd",
                ExePath = engine,
                TmpDir = System.IO.Path.Combine(root, "tmp"),
                SaveDir = root,
                SaveName = "job1",
                AutoRetryCount = 1
            }, reports));

            Assert.Equal([90, 100], reports.Select(report => report.Percent).Distinct());
        }
        finally
        {
            System.IO.Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task TryMergePartialSegmentsAsync_WhenCancelled_ReturnsNull()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_cancel_merge_" + System.Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var tmp = System.IO.Path.Combine(root, "tmp");
            var task = System.IO.Path.Combine(tmp, "job1");
            var segs = System.IO.Path.Combine(task, "0____");
            System.IO.Directory.CreateDirectory(segs);
            System.IO.File.WriteAllText(System.IO.Path.Combine(task, "raw.m3u8"), "#EXTINF:6,\nseg0.ts\n");
            System.IO.File.WriteAllText(System.IO.Path.Combine(segs, "0.ts"), "data");

            var service = new DownloadService();
            var options = new DownloadOptions
            {
                TmpDir = tmp,
                SaveName = "job1",
                SaveDir = root,
                AllowMissingSegments = true
            };

            using var cts = new System.Threading.CancellationTokenSource();
            cts.Cancel(); // Pre-cancelled

            var logs = new List<string>();
            var result = await service.TryMergePartialSegmentsAsync(
                options,
                msg => logs.Add(msg),
                cancellationToken: cts.Token);

            Assert.Null(result);
        }
        finally
        {
            try { System.IO.Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task TryCfFallbackAsync_PassesIsolatedSegDirEndingInJobId()
    {
        DownloadService.ScriptPathFinder = _ => @"C:\fake\m3u8_cf_bypass.py";
        DownloadService.PythonExecutableFinder = () => @"C:\fake\python.exe";
        try
        {
            var service = new DownloadService();
            System.Diagnostics.ProcessStartInfo? capturedPsi1 = null;
            System.Diagnostics.ProcessStartInfo? capturedPsi2 = null;

            var opt1 = new DownloadOptions { Input = "https://example.com/stream1.m3u8", SaveName = "vid1" };
            var opt2 = new DownloadOptions { Input = "https://example.com/stream2.m3u8", SaveName = "vid2" };

            await service.TryCfFallbackAsync(opt1, null, null, System.Threading.CancellationToken.None, psi =>
            {
                capturedPsi1 = psi;
                return Task.FromResult(true);
            });

            await service.TryCfFallbackAsync(opt2, null, null, System.Threading.CancellationToken.None, psi =>
            {
                capturedPsi2 = psi;
                return Task.FromResult(true);
            });

            Assert.NotNull(capturedPsi1);
            Assert.NotNull(capturedPsi2);

            var segDirIdx1 = capturedPsi1!.ArgumentList.IndexOf("--seg-dir");
            Assert.True(segDirIdx1 >= 0 && segDirIdx1 < capturedPsi1.ArgumentList.Count - 1);
            var segDir1 = capturedPsi1.ArgumentList[segDirIdx1 + 1];

            var segDirIdx2 = capturedPsi2!.ArgumentList.IndexOf("--seg-dir");
            Assert.True(segDirIdx2 >= 0 && segDirIdx2 < capturedPsi2.ArgumentList.Count - 1);
            var segDir2 = capturedPsi2.ArgumentList[segDirIdx2 + 1];

            var expectedJobId1 = CfCommandBuilder.ComputeJobId(opt1.Input, "vid1.mp4");
            var expectedJobId2 = CfCommandBuilder.ComputeJobId(opt2.Input, "vid2.mp4");

            Assert.EndsWith(expectedJobId1, segDir1);
            Assert.EndsWith(expectedJobId2, segDir2);
            Assert.NotEqual(segDir1, segDir2);
        }
        finally
        {
            DownloadService.ScriptPathFinder = null;
            DownloadService.PythonExecutableFinder = null;
        }
    }

    [Fact]
    public void TryCleanupTempDirectory_WhenManifestDeletedAndTrackSubdirRemains_CleansUpDirectory()
    {
        var tempRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nre_clean_test_" + System.Guid.NewGuid().ToString("N"));
        var taskDir = System.IO.Path.Combine(tempRoot, "MyEp53");
        var trackDir = System.IO.Path.Combine(taskDir, "0__avc1.640028,mp4a.40.2_6139667_");
        System.IO.Directory.CreateDirectory(trackDir);

        try
        {
            var options = new DownloadOptions
            {
                Input = "https://example.com/live.m3u8",
                SaveName = "MyEp53",
                TmpDir = tempRoot
            };

            var logs = new List<string>();
            DownloadService.TryCleanupTempDirectory(options, msg => logs.Add(msg));

            Assert.False(System.IO.Directory.Exists(taskDir));
            Assert.Contains(logs, l => l.Contains("Cleaned temporary task directory"));
        }
        finally
        {
            if (System.IO.Directory.Exists(tempRoot))
            {
                try { System.IO.Directory.Delete(tempRoot, recursive: true); } catch { }
            }
        }
    }

    private static async Task WaitUntilAsync(System.Func<bool> condition, int timeoutMs = 5000)
    {
        var start = System.DateTime.UtcNow;
        while (!condition())
        {
            if ((System.DateTime.UtcNow - start).TotalMilliseconds > timeoutMs)
                throw new System.TimeoutException("WaitUntilAsync timed out waiting for condition.");
            await Task.Delay(20);
        }
    }
}
