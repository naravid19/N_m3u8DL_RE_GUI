#nullable enable
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class JobsSummaryTests
{
    [Fact]
    public void Build_CountsEachStateThatHasJobs_InQueueOrder()
    {
        WithEnglish(() =>
        {
            var states = new[]
            {
                JobState.Failed, JobState.Running, JobState.Queued, JobState.Running,
                JobState.Stopping, JobState.Succeeded, JobState.Cancelled
            };

            Assert.Equal("2 running · 1 stopping · 1 queued · 1 failed", JobsSummary.Build(states));
        });
    }

    [Fact]
    public void Build_LeavesOutStatesWithNoJobs()
    {
        WithEnglish(() =>
        {
            Assert.Equal("1 queued", JobsSummary.Build(new[] { JobState.Queued, JobState.Succeeded }));
        });
    }

    [Fact]
    public void Build_IsEmpty_WhenNothingIsActiveOrFailed()
    {
        Assert.Equal(string.Empty, JobsSummary.Build(new[] { JobState.Succeeded, JobState.Cancelled }));
        Assert.Equal(string.Empty, JobsSummary.Build(System.Array.Empty<JobState>()));
    }

    [Fact]
    public void Build_FollowsTheLanguage()
    {
        var prev = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("zh-CN");
            var text = JobsSummary.Build(new[] { JobState.Running });
            Assert.DoesNotContain("running", text);
            Assert.Contains("1", text);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prev);
        }
    }

    private static void WithEnglish(System.Action body)
    {
        var prev = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            body();
        }
        finally
        {
            LanguageService.Default.SetLanguage(prev);
        }
    }
}
