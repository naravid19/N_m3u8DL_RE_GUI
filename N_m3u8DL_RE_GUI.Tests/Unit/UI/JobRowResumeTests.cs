#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

public class JobRowResumeTests
{
    private static JobRowViewModel Row(JobKind kind, JobState state)
    {
        var job = new DownloadJob("j", kind, "j", (_, _) => Task.FromResult(JobOutcome.Succeeded));
        job.SetState(state);
        return new JobRowViewModel(job);
    }

    [Theory]
    [InlineData(JobState.Failed)]
    [InlineData(JobState.Cancelled)]
    public void AnEngineJobThatEndedWithoutSucceedingCanBeResumed(JobState state)
    {
        Assert.True(Row(JobKind.Engine, state).CanResume);
    }

    [Theory]
    [InlineData(JobKind.Cloudflare)]
    [InlineData(JobKind.Abyss)]
    [InlineData(JobKind.Batch)]
    public void OnlyEngineJobsOfferResume_BecauseResumeRebuildsAnEngineRun(JobKind kind)
    {
        // ResumeJob always calls CreateEngineDownloadJob, so Resume on these would run the
        // wrong pipeline (an Abyss link handed to the engine, a batch script replaced by the form).
        var row = Row(kind, JobState.Failed);

        Assert.False(row.CanResume);
        Assert.Equal(System.Windows.Visibility.Collapsed, row.ResumeVisibility);
    }

    [Theory]
    [InlineData(JobState.Queued)]
    [InlineData(JobState.Running)]
    [InlineData(JobState.Stopping)]
    [InlineData(JobState.Succeeded)]
    public void AJobThatIsActiveOrDoneIsNotResumable(JobState state)
    {
        Assert.False(Row(JobKind.Engine, state).CanResume);
    }

    public static IEnumerable<object[]> AllKindAndStateCombinations()
    {
        foreach (JobKind kind in Enum.GetValues<JobKind>())
        {
            foreach (JobState state in Enum.GetValues<JobState>())
            {
                yield return new object[] { kind, state };
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllKindAndStateCombinations))]
    public void ResumeVisibility_IsVisibleOnlyForEngineInFailedOrCancelled(JobKind kind, JobState state)
    {
        var row = Row(kind, state);
        bool expected = kind == JobKind.Engine && state is JobState.Failed or JobState.Cancelled;

        Assert.Equal(expected, row.CanResume);
        Assert.Equal(expected ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed, row.ResumeVisibility);
    }
}
