#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core.Jobs;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core.Jobs;

public class JobConflictCheckerTests
{
    private static DownloadJob CreateJob(
        string id,
        string saveDir,
        string saveName,
        string? tmpDir = null,
        JobState state = JobState.Running)
    {
        var job = new DownloadJob(
            id,
            JobKind.Engine,
            id,
            (j, ct) => Task.FromResult(JobOutcome.Succeeded),
            saveDir: saveDir,
            saveName: saveName,
            tmpDir: tmpDir);
        job.SetState(state);
        return job;
    }

    [Fact]
    public void SameDirAndName_ReportsConflict()
    {
        var active = new List<DownloadJob>
        {
            CreateJob("job1", @"C:\Downloads\Videos", "clip1", @"C:\Temp\t1")
        };

        var conflict = JobConflictChecker.FindConflict(active, @"C:\Downloads\Videos", "clip1", @"C:\Temp\t2");

        Assert.NotNull(conflict);
        Assert.Equal("job1", conflict.Id);
    }

    [Fact]
    public void NormalisesPaths_CaseInsensitiveAndRelativeDots()
    {
        var active = new List<DownloadJob>
        {
            CreateJob("job1", @"C:\downloads\videos\", "movie", @"C:\temp")
        };

        var conflict = JobConflictChecker.FindConflict(active, @"c:\DOWNLOADS\sub\..\videos", "MOVIE", @"C:\other_temp");

        Assert.NotNull(conflict);
        Assert.Equal("job1", conflict.Id);
    }

    [Fact]
    public void DifferentDirSameName_NoConflictUnlessSameTmpDir()
    {
        var active = new List<DownloadJob>
        {
            CreateJob("job1", @"C:\Downloads\A", "video", @"C:\Temp\A")
        };

        var conflictDiffTmp = JobConflictChecker.FindConflict(active, @"C:\Downloads\B", "video", @"C:\Temp\B");
        Assert.Null(conflictDiffTmp);

        var conflictSameTmp = JobConflictChecker.FindConflict(active, @"C:\Downloads\B", "video", @"C:\Temp\A");
        Assert.NotNull(conflictSameTmp);
        Assert.Equal("job1", conflictSameTmp.Id);
    }

    [Fact]
    public void EmptyOrNullSaveName_NeverConflicts()
    {
        var active = new List<DownloadJob>
        {
            CreateJob("job1", @"C:\Downloads", "")
        };

        var conflict1 = JobConflictChecker.FindConflict(active, @"C:\Downloads", "", @"C:\Temp");
        var conflict2 = JobConflictChecker.FindConflict(active, @"C:\Downloads", null, @"C:\Temp");
        var conflict3 = JobConflictChecker.FindConflict(active, @"C:\Downloads", "   ", @"C:\Temp");

        Assert.Null(conflict1);
        Assert.Null(conflict2);
        Assert.Null(conflict3);
    }

    [Theory]
    [InlineData(JobState.Succeeded)]
    [InlineData(JobState.Failed)]
    [InlineData(JobState.Cancelled)]
    public void FinishedJobs_AreIgnored(JobState finishedState)
    {
        var finished = new List<DownloadJob>
        {
            CreateJob("job1", @"C:\Downloads", "clip", @"C:\Temp", state: finishedState)
        };

        var conflict = JobConflictChecker.FindConflict(finished, @"C:\Downloads", "clip", @"C:\Temp");

        Assert.Null(conflict);
    }

    [Theory]
    [InlineData(JobState.Queued)]
    [InlineData(JobState.Running)]
    [InlineData(JobState.Stopping)]
    public void ActiveJobs_AreChecked(JobState activeState)
    {
        var active = new List<DownloadJob>
        {
            CreateJob("job1", @"C:\Downloads", "clip", @"C:\Temp", state: activeState)
        };

        var conflict = JobConflictChecker.FindConflict(active, @"C:\Downloads", "clip", @"C:\Temp");

        Assert.NotNull(conflict);
        Assert.Equal("job1", conflict.Id);
    }

    [Fact]
    public void FreeSaveName_KeepsAFreeName()
    {
        var active = new List<DownloadJob> { CreateJob("job1", @"C:\Downloads", "Other") };

        Assert.Equal("Movie", JobConflictChecker.FreeSaveName(active, @"C:\Downloads", "Movie", _ => null));
    }

    [Fact]
    public void FreeSaveName_NumbersPastEveryActiveName()
    {
        // A second browser batch from the same page sends "Movie" and "Movie (2)" again
        // while the first batch still runs; nobody is there to answer a conflict dialog.
        var active = new List<DownloadJob>
        {
            CreateJob("job1", @"C:\Downloads", "Movie"),
            CreateJob("job2", @"C:\Downloads", "Movie (2)"),
            CreateJob("done", @"C:\Downloads", "Movie (3)", state: JobState.Succeeded)
        };

        Assert.Equal("Movie (3)", JobConflictChecker.FreeSaveName(active, @"C:\Downloads", "Movie", _ => null));
    }

    [Fact]
    public void FreeSaveName_AlsoAvoidsTheMp4NameCloudflareAndAbyssRunsUse()
    {
        var active = new List<DownloadJob> { CreateJob("cf", @"C:\Downloads", "Movie.mp4") };

        Assert.Equal("Movie (2)", JobConflictChecker.FreeSaveName(active, @"C:\Downloads", "Movie", _ => null));
    }

    [Fact]
    public void FreeSaveName_AvoidsATempFolderInUse()
    {
        var active = new List<DownloadJob> { CreateJob("job1", @"C:\A", "Movie", @"C:\Temp") };

        Assert.Equal("Movie (2)", JobConflictChecker.FreeSaveName(active, @"C:\B", "Movie", _ => @"C:\Temp"));
    }
}
