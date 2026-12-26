#nullable enable
using N_m3u8DL_RE_GUI.Core;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

public class SegmentAuditServiceTests : IDisposable
{
    private readonly string _root;

    public SegmentAuditServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "nre_audit_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string WriteTmpDir(int manifestSegments, int[] presentIndexes)
    {
        var tmp = Path.Combine(_root, "job_" + Guid.NewGuid().ToString("N")[..6]);
        var segs = Path.Combine(tmp, "0____");
        Directory.CreateDirectory(segs);

        var manifest = new System.Text.StringBuilder("#EXTM3U\n#EXT-X-TARGETDURATION:6\n");
        for (var i = 0; i < manifestSegments; i++)
        {
            manifest.Append("#EXTINF:6.000000,\n/seg-path/seg-").Append(i).Append(".ts\n");
            if (Array.IndexOf(presentIndexes, i) >= 0)
                File.WriteAllText(Path.Combine(segs, $"{i:D4}.ts"), "x");
        }
        File.WriteAllText(Path.Combine(tmp, "raw.m3u8"), manifest.ToString());
        return tmp;
    }

    [Fact]
    public void Audit_CompleteRun_ShouldReportNoMissing()
    {
        var tmp = WriteTmpDir(4, new[] { 0, 1, 2, 3 });
        var audit = SegmentAuditService.Audit(tmp);

        Assert.NotNull(audit);
        Assert.Equal(4, audit!.ManifestCount);
        Assert.Equal(4, audit.PresentCount);
        Assert.True(audit.IsComplete);
        Assert.Equal(1.0, audit.Completeness);
    }

    [Fact]
    public void Audit_PartialRun_ShouldListMissingIndexes()
    {
        var tmp = WriteTmpDir(10, new[] { 0, 1, 2, 4, 5, 6, 8, 9 });
        var audit = SegmentAuditService.Audit(tmp);

        Assert.NotNull(audit);
        Assert.Equal(10, audit!.ManifestCount);
        Assert.Equal(8, audit.PresentCount);
        Assert.Equal(new List<int> { 3, 7 }, audit.MissingIndexes);
        Assert.False(audit.IsComplete);
        Assert.Equal(0.8, audit.Completeness, precision: 5);
    }

    [Fact]
    public void Audit_EmptyOrInvalidDir_ShouldReturnNull()
    {
        Assert.Null(SegmentAuditService.Audit(_root)); // no raw.m3u8
        Assert.Null(SegmentAuditService.Audit(Path.Combine(_root, "does-not-exist")));
        Assert.Null(SegmentAuditService.Audit(""));
    }

    private static string MakeTaskDir(string tmpRoot, string leaf)
    {
        var task = Path.Combine(tmpRoot, leaf);
        Directory.CreateDirectory(task);
        File.WriteAllText(Path.Combine(task, "raw.m3u8"), "#EXTM3U");
        return task;
    }

    [Fact]
    public void ResolveTaskDir_AppendsSaveNameToTmpDir()
    {
        // Engine layout, verified against N_m3u8DL-RE: <tmp-dir>/<save-name>/raw.m3u8
        var tmpRoot = Path.Combine(_root, "tmp");
        var task = MakeTaskDir(tmpRoot, "Episode 1");

        Assert.Equal(task, SegmentAuditService.ResolveTaskDir(tmpRoot, "Episode 1"));
    }

    [Fact]
    public void ResolveTaskDir_SanitizesSaveNameLikeTheEngine()
    {
        var task = MakeTaskDir(_root, "a b_c");

        Assert.Equal(task, SegmentAuditService.ResolveTaskDir(_root, "a b:c"));
    }

    [Fact]
    public void ResolveTaskDir_NeverFallsBackToTheTmpRootOrASibling()
    {
        MakeTaskDir(_root, "other_job");

        Assert.Null(SegmentAuditService.ResolveTaskDir(_root, "missing"));
        Assert.Null(SegmentAuditService.ResolveTaskDir(_root, null));
        Assert.Null(SegmentAuditService.ResolveTaskDir(_root, "  "));
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData(" .. ")]
    public void ResolveTaskDir_DotNamesCannotEscapeTheTmpDir(string saveName)
    {
        // The result is deleted recursively, so it must never be the Temp Dir or its parent.
        // Manifests sit in both candidates so only the dot-name guard can reject them.
        var tmpRoot = Path.Combine(_root, "tmp");
        MakeTaskDir(tmpRoot, "x");
        File.WriteAllText(Path.Combine(tmpRoot, "raw.m3u8"), "#EXTM3U");
        File.WriteAllText(Path.Combine(_root, "raw.m3u8"), "#EXTM3U");

        Assert.Null(SegmentAuditService.ResolveTaskDir(tmpRoot, saveName));
    }

    [Fact]
    public void ResolveTaskDir_RequiresTheEngineManifest()
    {
        // A user folder that merely shares the name is not a task directory.
        Directory.CreateDirectory(Path.Combine(_root, "Holiday"));

        Assert.Null(SegmentAuditService.ResolveTaskDir(_root, "Holiday"));
    }

    [Theory]
    [InlineData("...")]
    [InlineData(". .")]
    public void ResolveTaskDirForCleanup_DotOnlyName_NeverResolvesToTheTempDirItself(string saveName)
    {
        // Windows drops a trailing dot-or-space segment, so "tmp\..." is "tmp\" and the
        // track-folder match would hand the whole user Temp Dir to the recursive delete.
        var tmpRoot = Path.Combine(_root, "tmp");
        Directory.CreateDirectory(Path.Combine(tmpRoot, "0__track"));

        Assert.Null(SegmentAuditService.ResolveTaskDirForCleanup(tmpRoot, saveName));
    }

    [Fact]
    public void ResolveTaskDirForCleanup_WithManifest_ResolvesTaskDir()
    {
        var tmpRoot = Path.Combine(_root, "tmp");
        var task = MakeTaskDir(tmpRoot, "Episode 1");

        Assert.Equal(task, SegmentAuditService.ResolveTaskDirForCleanup(tmpRoot, "Episode 1"));
    }

    [Fact]
    public void ResolveTaskDirForCleanup_WhenManifestDeleted_MatchesTrackSubdirectories()
    {
        // Models N_m3u8DL-RE's --del-after-done deleting raw.m3u8 and leaving empty track dir
        var task = Path.Combine(_root, "Zhe Tian Ep 53");
        var trackDir = Path.Combine(task, "0__avc1.640028,mp4a.40.2_6139667_");
        Directory.CreateDirectory(trackDir);

        Assert.Equal(task, SegmentAuditService.ResolveTaskDirForCleanup(_root, "Zhe Tian Ep 53"));
    }

    [Fact]
    public void ResolveTaskDirForCleanup_WhenManifestDeleted_MatchesMetaJson()
    {
        var task = Path.Combine(_root, "Ep1");
        Directory.CreateDirectory(task);
        File.WriteAllText(Path.Combine(task, "meta.json"), "{}");

        Assert.Equal(task, SegmentAuditService.ResolveTaskDirForCleanup(_root, "Ep1"));
    }

    [Fact]
    public void ResolveTaskDirForCleanup_RejectsUserFolder_WithNonTrackSubdirectories()
    {
        var userDir = Path.Combine(_root, "Holiday");
        Directory.CreateDirectory(Path.Combine(userDir, "Photos"));

        Assert.Null(SegmentAuditService.ResolveTaskDirForCleanup(_root, "Holiday"));
    }

    [Fact]
    public void ResolveTaskDirForCleanup_RejectsUserFolder_WithForeignFiles()
    {
        var userDir = Path.Combine(_root, "Holiday");
        Directory.CreateDirectory(Path.Combine(userDir, "0_track"));
        File.WriteAllText(Path.Combine(userDir, "family_photo.jpg"), "fake");

        Assert.Null(SegmentAuditService.ResolveTaskDirForCleanup(_root, "Holiday"));
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData(" .. ")]
    public void ResolveTaskDirForCleanup_DotNamesCannotEscape(string saveName)
    {
        var tmpRoot = Path.Combine(_root, "tmp");
        MakeTaskDir(tmpRoot, "x");

        Assert.Null(SegmentAuditService.ResolveTaskDirForCleanup(tmpRoot, saveName));
    }

    [Fact]
    public void ResolveTaskDirForCleanup_NullOrEmpty_ReturnsNull()
    {
        Assert.Null(SegmentAuditService.ResolveTaskDirForCleanup(_root, null));
        Assert.Null(SegmentAuditService.ResolveTaskDirForCleanup(_root, "   "));
        Assert.Null(SegmentAuditService.ResolveTaskDirForCleanup(_root, "nonexistent"));
    }

    [Fact]
    public void Audit_StrayDirectories_AreNotTracks()
    {
        var tmp = WriteTmpDir(2, new[] { 0, 1 });
        Directory.CreateDirectory(Path.Combine(tmp, ".cache"));
        Directory.CreateDirectory(Path.Combine(tmp, "notes"));

        var audit = SegmentAuditService.Audit(tmp);

        Assert.NotNull(audit);
        Assert.Equal(1, audit!.TrackCount);
        Assert.EndsWith("0____", audit.SegmentsDir);
    }

    [Fact]
    public void Audit_MultipleTrackDirs_ShouldAuditFirstAndReportTrackCount()
    {
        var tmp = WriteTmpDir(2, new[] { 0, 1 });
        Directory.CreateDirectory(Path.Combine(tmp, "1_aud"));
        Directory.CreateDirectory(Path.Combine(tmp, "10_sub"));

        var audit = SegmentAuditService.Audit(tmp);

        Assert.NotNull(audit);
        Assert.Equal(3, audit!.TrackCount);
        Assert.EndsWith("0____", audit.SegmentsDir);
    }

    [Fact]
    public void BuildConcatList_ShouldListSegmentsInOrdinalOrderAndTolerateGaps()
    {
        var segs = Path.Combine(_root, "segs");
        Directory.CreateDirectory(segs);
        foreach (var i in new[] { 2, 0, 3 }) // 1 is missing on purpose
            File.WriteAllText(Path.Combine(segs, $"{i:D4}.ts"), "x");

        var listPath = Path.Combine(_root, "concat.txt");
        Assert.NotNull(SegmentMergeService.BuildConcatList(segs, listPath));

        var lines = File.ReadAllLines(listPath);
        Assert.Equal(3, lines.Length);
        Assert.Contains("0000.ts", lines[0]);
        Assert.Contains("0002.ts", lines[1]);
        Assert.Contains("0003.ts", lines[2]);
    }

    [Fact]
    public void BuildConcatList_NoSegments_ShouldReturnNull()
    {
        var empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);
        Assert.Null(SegmentMergeService.BuildConcatList(empty, Path.Combine(_root, "c.txt")));
    }

    [Fact]
    public void BuildConcatList_UnpaddedNumbers_ShouldSortNumerically()
    {
        var segs = Path.Combine(_root, "segs_unpadded");
        Directory.CreateDirectory(segs);
        // If string.CompareOrdinal was used, "10.ts" would come before "2.ts"
        foreach (var name in new[] { "10.ts", "2.ts", "0.ts", "1.ts" })
            File.WriteAllText(Path.Combine(segs, name), "x");

        var listPath = Path.Combine(_root, "concat_unpadded.txt");
        Assert.NotNull(SegmentMergeService.BuildConcatList(segs, listPath));

        var lines = File.ReadAllLines(listPath);
        Assert.Equal(4, lines.Length);
        Assert.Contains("0.ts", lines[0]);
        Assert.Contains("1.ts", lines[1]);
        Assert.Contains("2.ts", lines[2]);
        Assert.Contains("10.ts", lines[3]);
    }
}
