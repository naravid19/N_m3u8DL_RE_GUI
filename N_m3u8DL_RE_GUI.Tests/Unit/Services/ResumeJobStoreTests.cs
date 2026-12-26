#nullable enable
using System;
using System.IO;
using N_m3u8DL_RE_GUI.Core.Resume;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

public class ResumeJobStoreTests : IDisposable
{
    private readonly string _testDir;
    private readonly string _recordPath;
    private readonly ResumeJobStore _store;

    public ResumeJobStoreTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "NRE_ResumeTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDir);
        _recordPath = Path.Combine(_testDir, "active-job.json");
        _store = new ResumeJobStore(_recordPath);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testDir))
            {
                Directory.Delete(_testDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup exceptions in tests
        }
    }

    // A derived temp dir (below .nre-tmp) belongs to one job, so discarding may delete it whole.
    private string OwnedTmp(string name) => Path.Combine(_testDir, ".nre-tmp", name);

    [Fact]
    public void Discard_WithAUserSuppliedSharedTmpDir_DeletesOnlyTheTaskDirectory()
    {
        // --tmp-dir is returned verbatim, so it can hold other jobs' folders and the user's files.
        var shared = Path.Combine(_testDir, "my_shared_tmp");
        var thisTask = Path.Combine(shared, "Job");
        var otherJob = Path.Combine(shared, "Other Episode");
        Directory.CreateDirectory(Path.Combine(thisTask, "0__video"));
        Directory.CreateDirectory(otherJob);
        File.WriteAllBytes(Path.Combine(thisTask, "meta.json"), new byte[16]);
        File.WriteAllBytes(Path.Combine(thisTask, "0__video", "seg1.ts"), new byte[1024]);
        File.WriteAllBytes(Path.Combine(otherJob, "seg1.ts"), new byte[1024]);
        File.WriteAllBytes(Path.Combine(shared, "notes.txt"), new byte[8]);

        var job = _store.Begin("https://cdn.example.com/m.m3u8", "Job", _testDir, shared);
        Assert.NotNull(job);

        Assert.True(_store.Discard(job.JobId));

        Assert.False(Directory.Exists(thisTask));
        Assert.True(File.Exists(Path.Combine(otherJob, "seg1.ts")));
        Assert.True(File.Exists(Path.Combine(shared, "notes.txt")));
    }

    [Fact]
    public void Discard_WithASharedTmpDirHoldingNoTaskDirectory_DeletesNothing()
    {
        var shared = Path.Combine(_testDir, "my_shared_tmp");
        Directory.CreateDirectory(shared);
        File.WriteAllBytes(Path.Combine(shared, "notes.txt"), new byte[8]);

        var job = _store.Begin("https://cdn.example.com/m.m3u8", "Job", _testDir, shared);
        Assert.NotNull(job);

        Assert.True(_store.Discard(job.JobId));

        Assert.True(File.Exists(Path.Combine(shared, "notes.txt")));
    }

    [Fact]
    public void Begin_ThenTryFind_ReturnsTheJob()
    {
        var tmpDir = OwnedTmp("tmp_ep4");
        Directory.CreateDirectory(tmpDir);
        File.WriteAllBytes(Path.Combine(tmpDir, "seg1.ts"), new byte[1024]);

        var job = _store.Begin("https://cdn.example.com/master.m3u8", "Episode 4", @"D:\Videos", tmpDir);
        Assert.NotNull(job);

        var found = _store.TryFindResumable();
        Assert.NotNull(found);
        Assert.Equal("Episode 4", found.SaveName);
        Assert.Equal(@"D:\Videos", found.SaveDir);
        Assert.Equal(tmpDir, found.TmpDir);
        Assert.Equal("cdn.example.com", found.SourceHost);
        Assert.Equal(1024, found.ExistingBytes);
    }

    [Fact]
    public void Complete_RemovesTheRecord()
    {
        var tmpDir = OwnedTmp("tmp_complete");
        Directory.CreateDirectory(tmpDir);
        File.WriteAllBytes(Path.Combine(tmpDir, "seg1.ts"), new byte[512]);

        var job = _store.Begin("https://cdn.example.com/master.m3u8", "Ep", _testDir, tmpDir);
        Assert.NotNull(job);
        var jobPath = _store.GetJobFilePath(job.JobId!);
        Assert.True(File.Exists(jobPath));

        _store.Complete(job.JobId);
        Assert.False(File.Exists(jobPath));
        Assert.Null(_store.TryFindResumable(job.JobId));
    }

    [Fact]
    public void TryFind_WithNoRecord_ReturnsNull()
    {
        Assert.Null(_store.TryFindResumable());
    }

    [Fact]
    public void TryFind_WithARecordButAnEmptyTmpDir_ReturnsNullAndCleansUp()
    {
        var emptyTmp = OwnedTmp("empty_tmp");
        Directory.CreateDirectory(emptyTmp);

        var job = _store.Begin("https://cdn.example.com/master.m3u8", "Ep", _testDir, emptyTmp);
        Assert.NotNull(job);
        var jobPath = _store.GetJobFilePath(job.JobId!);
        Assert.True(File.Exists(jobPath));

        var found = _store.TryFindResumable(job.JobId);
        Assert.Null(found);
        Assert.False(File.Exists(jobPath));
    }

    [Fact]
    public void TryFind_ReportsHowManyBytesAreAlreadyOnDisk()
    {
        var tmpDir = OwnedTmp("tmp_bytes");
        Directory.CreateDirectory(tmpDir);
        File.WriteAllBytes(Path.Combine(tmpDir, "seg1.ts"), new byte[2000]);
        File.WriteAllBytes(Path.Combine(tmpDir, "seg2.ts"), new byte[3000]);

        _store.Begin("https://cdn.example.com/master.m3u8", "Ep", _testDir, tmpDir);

        var found = _store.TryFindResumable();
        Assert.NotNull(found);
        Assert.Equal(5000, found.ExistingBytes);
    }

    [Fact]
    public void TryFind_WithACorruptRecord_ReturnsNullRatherThanThrowing()
    {
        var corruptPath = _store.GetJobFilePath("corrupt_job");
        Directory.CreateDirectory(_store.JobsDirectory);
        File.WriteAllText(corruptPath, "{ corrupt json !!");

        var found = _store.TryFindResumable("corrupt_job");
        Assert.Null(found);
    }

    [Fact]
    public void TryFind_WithAMissingTmpDirectory_ReturnsNull()
    {
        var missingDir = OwnedTmp("non_existent_folder");

        _store.Begin("https://cdn.example.com/master.m3u8", "Ep", _testDir, missingDir);

        var found = _store.TryFindResumable();
        Assert.Null(found);
    }

    [Fact]
    public void Begin_StoresOnlyTheHostNeverTheFullUrl()
    {
        var tmpDir = OwnedTmp("tmp_sec");
        Directory.CreateDirectory(tmpDir);
        File.WriteAllBytes(Path.Combine(tmpDir, "seg1.ts"), new byte[100]);

        var job = _store.Begin("https://cdn.example.com/v/master.m3u8?token=SECRET&auth=PASS", "Ep", _testDir, tmpDir);
        Assert.NotNull(job);
        Assert.Equal("cdn.example.com", job.SourceHost);

        var jobPath = _store.GetJobFilePath(job.JobId!);
        var raw = File.ReadAllText(jobPath);
        Assert.DoesNotContain("SECRET", raw);
        Assert.DoesNotContain("PASS", raw);
        Assert.DoesNotContain("token", raw);
    }

    [Fact]
    public void MultipleJobs_CanExistIndependently_AndCompleteIndependently()
    {
        var tmpDir1 = OwnedTmp("tmp1");
        var tmpDir2 = OwnedTmp("tmp2");
        Directory.CreateDirectory(tmpDir1);
        Directory.CreateDirectory(tmpDir2);
        File.WriteAllBytes(Path.Combine(tmpDir1, "seg1.ts"), new byte[100]);
        File.WriteAllBytes(Path.Combine(tmpDir2, "seg2.ts"), new byte[200]);

        var job1 = _store.Begin("https://a.example.com/1", "Job 1", _testDir, tmpDir1, jobId: "job_1");
        var job2 = _store.Begin("https://b.example.com/2", "Job 2", _testDir, tmpDir2, jobId: "job_2");

        Assert.NotNull(job1);
        Assert.NotNull(job2);

        var found1 = _store.TryFindResumable("job_1");
        Assert.NotNull(found1);
        Assert.Equal("Job 1", found1.SaveName);

        var found2Pre = _store.TryFindResumable("job_2");
        Assert.NotNull(found2Pre);
        Assert.Equal("Job 2", found2Pre.SaveName);

        _store.Complete("job_1");
        Assert.Null(_store.TryFindResumable("job_1"));

        var found2 = _store.TryFindResumable("job_2");
        Assert.NotNull(found2);
        Assert.Equal("Job 2", found2.SaveName);
    }

    [Fact]
    public void Discard_RemovesBothTheRecordAndThePartialFiles()
    {
        var tmpDir = OwnedTmp("tmp_discard");
        Directory.CreateDirectory(tmpDir);
        File.WriteAllBytes(Path.Combine(tmpDir, "seg1.ts"), new byte[1024]);

        var job = _store.Begin("https://cdn.example.com/m.m3u8", "Job", _testDir, tmpDir);
        Assert.NotNull(job);
        var jobPath = _store.GetJobFilePath(job.JobId!);
        Assert.True(File.Exists(jobPath));
        Assert.True(Directory.Exists(tmpDir));

        var discarded = _store.Discard(job.JobId);
        Assert.True(discarded);
        Assert.False(File.Exists(jobPath));
        Assert.False(Directory.Exists(tmpDir));
    }

    [Fact]
    public void Discard_DeletesTaskDirectoryAndRecord_LeavesSiblingFolderAndSiblingFileUntouched()
    {
        var parentDir = Path.Combine(_testDir, "downloads_parent");
        var taskDir = Path.Combine(parentDir, ".nre-tmp", "Job_Task");
        var siblingFolder = Path.Combine(parentDir, "sibling_dir");
        var siblingFile = Path.Combine(parentDir, "sibling_file.txt");

        Directory.CreateDirectory(taskDir);
        Directory.CreateDirectory(siblingFolder);
        File.WriteAllBytes(Path.Combine(taskDir, "seg1.ts"), new byte[512]);
        File.WriteAllBytes(Path.Combine(siblingFolder, "preserved.dat"), new byte[256]);
        File.WriteAllText(siblingFile, "preserved content");

        var job = _store.Begin("https://cdn.example.com/stream.m3u8", "Job_Task", _testDir, taskDir);
        Assert.NotNull(job);
        var jobPath = _store.GetJobFilePath(job.JobId!);
        Assert.True(File.Exists(jobPath));

        var discarded = _store.Discard(job.JobId);
        Assert.True(discarded);

        Assert.False(File.Exists(jobPath));
        Assert.False(Directory.Exists(taskDir));
        Assert.True(Directory.Exists(siblingFolder));
        Assert.True(File.Exists(Path.Combine(siblingFolder, "preserved.dat")));
        Assert.True(File.Exists(siblingFile));
    }

    [Fact]
    public void GetOwnedTaskDirectory_ReturnsTaskDirectoryWhenFolderExists_AndNullWhenMissing()
    {
        var existingDir = OwnedTmp("existing_task");
        Directory.CreateDirectory(existingDir);
        var missingDir = OwnedTmp("missing_task");

        var jobExisting = _store.Begin("https://cdn.example.com/1.m3u8", "Job 1", _testDir, existingDir);
        var jobMissing = _store.Begin("https://cdn.example.com/2.m3u8", "Job 2", _testDir, missingDir);

        Assert.Equal(existingDir, ResumeJobStore.GetOwnedTaskDirectory(jobExisting));
        Assert.Null(ResumeJobStore.GetOwnedTaskDirectory(jobMissing));
        Assert.Null(ResumeJobStore.GetOwnedTaskDirectory(null));

        // User-supplied shared temp directory: returns engine task directory inside it
        var sharedTmp = Path.Combine(_testDir, "user_shared_tmp");
        var engineTaskDir = Path.Combine(sharedTmp, "Ep1");
        Directory.CreateDirectory(engineTaskDir);
        File.WriteAllBytes(Path.Combine(engineTaskDir, "meta.json"), new byte[16]);

        var jobShared = _store.Begin("https://cdn.example.com/3.m3u8", "Ep1", _testDir, sharedTmp);
        Assert.Equal(engineTaskDir, ResumeJobStore.GetOwnedTaskDirectory(jobShared));
    }

    [Fact]
    public void GetOwnedTaskDirectory_IsExactlyTheFolderDiscardDeletes()
    {
        var sharedTmp = Path.Combine(_testDir, "user_shared_tmp");
        var engineTaskDir = Path.Combine(sharedTmp, "Ep1");
        var otherTaskDir = Path.Combine(sharedTmp, "Ep2");
        Directory.CreateDirectory(engineTaskDir);
        Directory.CreateDirectory(otherTaskDir);
        File.WriteAllBytes(Path.Combine(engineTaskDir, "meta.json"), new byte[16]);
        File.WriteAllBytes(Path.Combine(otherTaskDir, "seg1.ts"), new byte[16]);

        var job = _store.Begin("https://cdn.example.com/1.m3u8", "Ep1", _testDir, sharedTmp);
        Assert.NotNull(job);
        var shown = ResumeJobStore.GetOwnedTaskDirectory(job);

        Assert.True(_store.Discard(job.JobId));

        Assert.Equal(engineTaskDir, shown);
        Assert.False(Directory.Exists(shown));
        Assert.True(Directory.Exists(sharedTmp));
        Assert.True(File.Exists(Path.Combine(otherTaskDir, "seg1.ts")));
    }

    [Fact]
    public void Discard_WithAFileLockedByAnotherProcess_ReportsFailureAndKeepsTheRecord()
    {
        var tmpDir = OwnedTmp("tmp_locked");
        Directory.CreateDirectory(tmpDir);
        var lockedFilePath = Path.Combine(tmpDir, "locked.ts");
        File.WriteAllBytes(lockedFilePath, new byte[1024]);

        var job = _store.Begin("https://cdn.example.com/m.m3u8", "Job", _testDir, tmpDir);
        Assert.NotNull(job);
        var jobPath = _store.GetJobFilePath(job.JobId!);

        // Lock the file for reading and writing exclusively
        using var stream = new FileStream(lockedFilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var discarded = _store.Discard(job.JobId);
        Assert.False(discarded);
        Assert.True(File.Exists(jobPath));
        Assert.True(Directory.Exists(tmpDir));
    }

    [Fact]
    public void MigrateLegacy_CopiesOldRecord_Verifies_AndDeletesOldFile()
    {
        var tmpDir = OwnedTmp("tmp_legacy");
        Directory.CreateDirectory(tmpDir);
        File.WriteAllBytes(Path.Combine(tmpDir, "seg.ts"), new byte[2048]);

        // Place legacy active-job.json directly
        var legacyJson = System.Text.Json.JsonSerializer.Serialize(new ResumeJob(
            SaveName: "Legacy Video",
            SaveDir: @"D:\Videos",
            TmpDir: tmpDir,
            SourceHost: "legacy.example.com",
            StartedAt: DateTimeOffset.UtcNow
        ), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

        File.WriteAllText(_recordPath, legacyJson);
        Assert.True(File.Exists(_recordPath));

        // When accessing store, migration executes
        var found = _store.TryFindResumable();
        Assert.NotNull(found);
        Assert.Equal("Legacy Video", found.SaveName);
        Assert.Equal(2048, found.ExistingBytes);

        // Old file is deleted upon verified copy
        Assert.False(File.Exists(_recordPath));
        // New file exists in jobs/
        var migratedJobPath = _store.GetJobFilePath(found.JobId!);
        Assert.True(File.Exists(migratedJobPath));
    }

    [Fact]
    public void TwoDownloadsWithDifferentNamesNeverShareATempDirectory()
    {
        // The leak: a resumed job's directory persisted into the next download,
        // and del-after-done then wiped the first job's partial.
        var first = ResumePaths.ResolveTmpDir(null, null, null, @"D:\Videos", "Episode 4");
        var second = ResumePaths.ResolveTmpDir(null, null, null, @"D:\Videos", "Episode 5");

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void ResumingOneJobDoesNotChangeWhereTheNextJobGoes()
    {
        var duringResume = ResumePaths.ResolveTmpDir(null, @"D:\Videos\.nre-tmp\Episode 4", "Episode 4", @"D:\Videos", "Episode 4");
        var next = ResumePaths.ResolveTmpDir(null, null, null, @"D:\Videos", "Episode 5");

        Assert.NotEqual(duringResume, next);
        Assert.Equal(ResumePaths.DeriveTmpDir(@"D:\Videos", "Episode 5"), next);
    }
}
