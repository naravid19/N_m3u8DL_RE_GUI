#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

public class BatchScriptServiceTests
{
    [Fact]
    public void CountItems_MatchesWhatABatchRunStarts()
    {
        var tempDir = Directory.CreateTempSubdirectory("batch-count-test");
        try
        {
            // Folder: only .m3u8 and .mpd files run
            File.WriteAllText(Path.Combine(tempDir.FullName, "a.m3u8"), "x");
            File.WriteAllText(Path.Combine(tempDir.FullName, "b.MPD"), "x");
            File.WriteAllText(Path.Combine(tempDir.FullName, "c.m3u8"), "x");
            File.WriteAllText(Path.Combine(tempDir.FullName, "notes.txt"), "x");
            Assert.Equal(3, BatchScriptService.CountItems(tempDir.FullName));

            // List file: blank, comment and invalid lines do not run
            var list = Path.Combine(tempDir.FullName, "list.txt");
            File.WriteAllLines(list, new[] { "https://example.com/1.m3u8", "", "# note", "invalid line", "https://example.com/2.m3u8" });
            Assert.Equal(2, BatchScriptService.CountItems(list));

            Assert.Equal(0, BatchScriptService.CountItems(Path.Combine(tempDir.FullName, "missing.txt")));
            Assert.Equal(0, BatchScriptService.CountItems(null));
            Assert.Equal(0, BatchScriptService.CountItems("  "));
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void IsBatchInput_ShouldMatchLegacyConditions()
    {
        var service = new BatchScriptService();
        var tempDir = Directory.CreateTempSubdirectory("batch-input-test");
        var txtFile = Path.Combine(tempDir.FullName, "list.txt");
        var txtUpperFile = Path.Combine(tempDir.FullName, "list_upper.TXT");
        File.WriteAllText(txtFile, "https://example.com/video.m3u8");
        File.WriteAllText(txtUpperFile, "https://example.com/video.m3u8");

        try
        {
            Assert.True(service.IsBatchInput(txtFile));
            Assert.True(service.IsBatchInput(txtUpperFile));
            Assert.True(service.IsBatchInput(tempDir.FullName));
            Assert.False(service.IsBatchInput("https://example.com/list.txt"));
            Assert.False(service.IsBatchInput(string.Empty));
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task BuildScriptAsync_WithNullOrEmptyInputs_ShouldThrowArgumentException()
    {
        var service = new BatchScriptService();

        await Assert.ThrowsAsync<ArgumentException>("inputPath", () =>
            service.BuildScriptAsync("", "exe.exe", _ => Task.FromResult("t"), (_, _) => ""));

        await Assert.ThrowsAsync<ArgumentException>("exePath", () =>
            service.BuildScriptAsync("valid.txt", "", _ => Task.FromResult("t"), (_, _) => ""));
    }

    [Fact]
    public async Task BuildScriptAsync_WithDirectoryInput_ShouldIncludeOnlyM3u8AndMpd()
    {
        var service = new BatchScriptService();
        var tempDir = Directory.CreateTempSubdirectory("batch-dir-test");
        var m3u8Path = Path.Combine(tempDir.FullName, "video_a.m3u8");
        var mpdPath = Path.Combine(tempDir.FullName, "video_b.mpd");
        var ignoredPath = Path.Combine(tempDir.FullName, "ignored.txt");

        File.WriteAllText(m3u8Path, string.Empty);
        File.WriteAllText(mpdPath, string.Empty);
        File.WriteAllText(ignoredPath, string.Empty);

        var resolvedTitles = new List<string>();
        try
        {
            var result = await service.BuildScriptAsync(
                inputPath: tempDir.FullName,
                exePath: @"C:\Tools\N_m3u8DL-RE.exe",
                resolveTitleAsync: input => Task.FromResult("Title-" + Path.GetFileNameWithoutExtension(input)),
                buildArgsForInput: (_, title) => { resolvedTitles.Add(title); return "--test 100%"; });

            var lines = result.Content
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .ToList();

            Assert.Contains("batch_", Path.GetFileName(result.FilePath));
            Assert.EndsWith(".bat", result.FilePath);
            Assert.Contains("@echo off", lines);
            Assert.Contains("chcp 65001 >nul", lines);
            Assert.Contains("::Created by N_m3u8DL_RE_GUI", result.Content);
            Assert.Equal(2, lines.Count(line => line.StartsWith("TITLE \"[", StringComparison.Ordinal)));
            Assert.Equal(2, lines.Count(line => line.StartsWith("\"C:\\Tools\\N_m3u8DL-RE.exe\" ", StringComparison.Ordinal)));
            Assert.Contains(lines, line => line.Contains("--test 100%%", StringComparison.Ordinal));
            Assert.Equal(2, resolvedTitles.Count);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task BuildScriptAsync_NamesTheEngineByItsFullPath()
    {
        // The engine field holds a bare name on a first run. cmd.exe does not look in the current
        // folder for it when NoDefaultCurrentDirectoryInExePath is set, so every item failed.
        var tempDir = Directory.CreateTempSubdirectory("batch-exe");
        try
        {
            var list = Path.Combine(tempDir.FullName, "list.txt");
            File.WriteAllText(list, "one,https://cdn.example.com/a.m3u8");

            var result = await new BatchScriptService().BuildScriptAsync(
                list, "N_m3u8DL-RE.exe", _ => Task.FromResult("t"), (_, _) => "--x");

            Assert.Contains($"\"{Path.Combine(Environment.CurrentDirectory, "N_m3u8DL-RE.exe")}\" --x", result.Content);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task BuildScriptAsync_ShouldGenerateUniqueFilePathPerCall()
    {
        var service = new BatchScriptService();
        var tempDir = Directory.CreateTempSubdirectory("batch-unique");
        var txtPath = Path.Combine(tempDir.FullName, "list.txt");
        File.WriteAllLines(txtPath, new[] { "https://example.com/ep1.m3u8" });

        try
        {
            var result1 = await service.BuildScriptAsync(txtPath, @"C:\exe.exe", _ => Task.FromResult("t"), (_, _) => "");
            var result2 = await service.BuildScriptAsync(txtPath, @"C:\exe.exe", _ => Task.FromResult("t"), (_, _) => "");

            Assert.NotEqual(result1.FilePath, result2.FilePath);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task BuildScriptAsync_WithDirectoryInput_ShouldBeDeterministicByPathOrder()
    {
        var service = new BatchScriptService();
        var tempDir = Directory.CreateTempSubdirectory("batch-dir-order");
        var second = Path.Combine(tempDir.FullName, "b_video.m3u8");
        var first = Path.Combine(tempDir.FullName, "a_video.m3u8");
        File.WriteAllText(second, string.Empty);
        File.WriteAllText(first, string.Empty);

        try
        {
            var result = await service.BuildScriptAsync(
                inputPath: tempDir.FullName,
                exePath: @"C:\Tools\N_m3u8DL-RE.exe",
                resolveTitleAsync: input => Task.FromResult("Title-" + Path.GetFileNameWithoutExtension(input)),
                buildArgsForInput: (input, _) => $"--input \"{input}\"");

            var titleLines = result.Content
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
                .Where(line => line.StartsWith("TITLE \"[", StringComparison.Ordinal))
                .ToList();

            Assert.Equal(2, titleLines.Count);
            Assert.Contains("a_video", titleLines[0]);
            Assert.Contains("b_video", titleLines[1]);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task BuildScriptAsync_WithDirectoryInput_ShouldUseFileNameAsTitle_WithoutResolverCall()
    {
        var service = new BatchScriptService();
        var tempDir = Directory.CreateTempSubdirectory("batch-dir-title");
        var filePath = Path.Combine(tempDir.FullName, "episode_01.m3u8");
        File.WriteAllText(filePath, string.Empty);

        var resolverCallCount = 0;
        try
        {
            var result = await service.BuildScriptAsync(
                inputPath: tempDir.FullName,
                exePath: @"C:\Tools\N_m3u8DL-RE.exe",
                resolveTitleAsync: _ =>
                {
                    resolverCallCount++;
                    return Task.FromResult("ShouldNotBeUsed");
                },
                buildArgsForInput: (_, _) => "--test");

            Assert.Contains("TITLE \"[1/1] - episode_01\"", result.Content);
            Assert.Equal(0, resolverCallCount);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task BuildScriptAsync_WithTxtInput_ShouldUseParsedItemIndexDenominator()
    {
        var service = new BatchScriptService();
        var tempDir = Directory.CreateTempSubdirectory("batch-txt-test");
        var txtPath = Path.Combine(tempDir.FullName, "list.txt");
        File.WriteAllLines(txtPath, new[]
        {
            "#comment",
            "//another comment",
            "Episode 1,https://example.com/ep1.m3u8",
            "https://example.com/ep2.m3u8",
            "invalid-format"
        });

        var resolverCallCount = 0;
        try
        {
            var result = await service.BuildScriptAsync(
                inputPath: txtPath,
                exePath: @"C:\Tools\N_m3u8DL-RE.exe",
                resolveTitleAsync: _ =>
                {
                    resolverCallCount++;
                    return Task.FromResult("Auto-Title");
                },
                buildArgsForInput: (_, _) => "--arg 9%");

            Assert.Contains("TITLE \"[1/2] - Episode 1\"", result.Content);
            Assert.Contains("TITLE \"[2/2] - Auto-Title\"", result.Content);
            Assert.Equal(1, resolverCallCount);
            Assert.Equal(2, result.Content.Split('\n').Count(line =>
                line.StartsWith("\"C:\\Tools\\N_m3u8DL-RE.exe\" ", StringComparison.Ordinal)));
            Assert.Contains("--arg 9%%", result.Content);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task BuildScriptAsync_WithTxtInput_ShouldEscapeTitleForBatchContext()
    {
        var service = new BatchScriptService();
        var tempDir = Directory.CreateTempSubdirectory("batch-txt-escape");
        var txtPath = Path.Combine(tempDir.FullName, "list.txt");
        File.WriteAllLines(txtPath, new[]
        {
            "Episode \"100%\",https://example.com/ep1.m3u8"
        });

        try
        {
            var result = await service.BuildScriptAsync(
                inputPath: txtPath,
                exePath: @"C:\Tools\N_m3u8DL-RE.exe",
                resolveTitleAsync: _ => Task.FromResult(string.Empty),
                buildArgsForInput: (_, _) => "--arg");

            Assert.Contains("TITLE \"[1/1] - Episode '100%%'\"", result.Content);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task BuildScriptAsync_WhenTitleResolutionFails_ShouldFallbackToUrl()
    {
        var service = new BatchScriptService();
        var tempDir = Directory.CreateTempSubdirectory("batch-fallback");
        var txtPath = Path.Combine(tempDir.FullName, "list.txt");
        const string targetUrl = "https://example.com/failed-stream.m3u8";
        File.WriteAllLines(txtPath, new[] { targetUrl });

        try
        {
            var result = await service.BuildScriptAsync(
                inputPath: txtPath,
                exePath: @"C:\Tools\N_m3u8DL-RE.exe",
                resolveTitleAsync: _ => throw new InvalidOperationException("HTTP Timeout"),
                buildArgsForInput: (_, _) => "--arg");

            Assert.Contains(targetUrl, result.Content);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void SaveScript_ShouldWriteUtf8WithoutBom()
    {
        var service = new BatchScriptService();
        var tempFile = Path.GetTempFileName();
        try
        {
            service.SaveScript(tempFile, "hello");

            var bytes = File.ReadAllBytes(tempFile);
            Assert.True(bytes.Length >= 5);
            Assert.False(bytes.Length >= 3 &&
                         bytes[0] == 0xEF &&
                         bytes[1] == 0xBB &&
                         bytes[2] == 0xBF);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task BothBatchPaths_ShouldEmitTheSamePreamble()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"batch_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var m3u8File = Path.Combine(directory, "video.m3u8");
        await File.WriteAllTextAsync(m3u8File, string.Empty);
        var textFile = Path.Combine(directory, "list.txt");
        await File.WriteAllTextAsync(textFile, "https://example.com/a.m3u8");

        try
        {
            var service = new BatchScriptService();
            var fromDirectory = await service.BuildScriptAsync(
                directory, @"C:\re.exe", _ => Task.FromResult("t"), (_, _) => "--args");
            var fromTextFile = await service.BuildScriptAsync(
                textFile, @"C:\re.exe", _ => Task.FromResult("t"), (_, _) => "--args");

            static string Preamble(string script) =>
                string.Join("\n", script.Split('\n').Take(3).Select(l => l.TrimEnd('\r')));

            Assert.Equal(Preamble(fromDirectory.Content), Preamble(fromTextFile.Content));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

