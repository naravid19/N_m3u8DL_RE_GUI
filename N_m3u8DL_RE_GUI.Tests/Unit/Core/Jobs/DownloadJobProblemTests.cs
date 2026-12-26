#nullable enable
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Core.Jobs;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core.Jobs;

public class DownloadJobProblemTests
{
    private static DownloadJob NewJob() =>
        new("job-1", JobKind.Engine, "Test", (_, _) => Task.FromResult(JobOutcome.Succeeded));

    [Theory]
    [InlineData("07:07:42.314 WARN : No connection could be made. (127.0.0.1:9) (4/10)", "No connection could be made. (127.0.0.1:9) (4/10)")]
    [InlineData("22:36:19.034 ERROR: HTTP 403 Forbidden", "HTTP 403 Forbidden")]
    public void ProblemText_ReadsTheMessageOfAStampedWarningOrError(string line, string expected)
    {
        Assert.Equal(expected, LogLevelClassifier.ProblemText(line));
    }

    [Theory]
    [InlineData("07:07:40.262 INFO : Loading URL: http://127.0.0.1:9/x.m3u8")]
    [InlineData("22:36:19.034 ERROR: Failed")]           // the engine's generic last line names no cause
    [InlineData("Download failed")]                       // unstamped GUI text is not an engine report
    [InlineData("")]
    [InlineData(null)]
    public void ProblemText_IsNullForLinesThatNameNoCause(string? line)
    {
        Assert.Null(LogLevelClassifier.ProblemText(line));
    }

    [Fact]
    public void AppendLog_KeepsTheLatestProblem_AndTellsTheRow()
    {
        var job = NewJob();
        var changes = 0;
        job.Changed += _ => changes++;

        job.AppendLog("07:07:40.262 INFO : Loading URL: http://127.0.0.1:9/x.m3u8");
        Assert.Null(job.LastProblem);
        Assert.Equal(0, changes);

        job.AppendLog("07:07:42.314 WARN : Connection refused (1/10)");
        Assert.Equal("Connection refused (1/10)", job.LastProblem);
        Assert.Equal(1, changes);

        job.AppendLog("07:07:43.000 ERROR: Failed");
        Assert.Equal("Connection refused (1/10)", job.LastProblem);
        Assert.Equal(1, changes);

        // The same warning again changes nothing on the row, so it must not refresh it.
        job.AppendLog("07:07:44.000 WARN : Connection refused (1/10)");
        Assert.Equal(1, changes);
    }
}
