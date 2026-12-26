#nullable enable
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

public class JobTableColumnsTests
{
    private const double Actions = 120;

    [Fact]
    public void ShowsEveryColumn_WhenNameStillGetsItsMinimum()
    {
        Assert.True(JobTableColumns.Shown(1000, Actions).SetEquals(new[] { "Kind", "TimeLeft", "Speed", "Size" }));
    }

    [Fact]
    public void DropsKindThenTimeLeft_First()
    {
        var shown = JobTableColumns.Shown(750, Actions);
        Assert.DoesNotContain("Kind", shown);
        Assert.DoesNotContain("TimeLeft", shown);
        Assert.Contains("Speed", shown);
        Assert.Contains("Size", shown);
    }

    [Fact]
    public void DropsEveryOptionalColumn_AtTheSmallestWindow()
    {
        Assert.Empty(JobTableColumns.Shown(520, Actions));
    }

    [Theory]
    [InlineData(520)]
    [InlineData(640)]
    [InlineData(750)]
    [InlineData(1000)]
    public void NameKeepsItsMinimum_WheneverTheTableCanGiveIt(double width)
    {
        var shown = JobTableColumns.Shown(width, Actions);
        var used = 26 + 164 + 30 + Actions;
        foreach (var (name, w) in JobTableColumns.Optional)
            if (shown.Contains(name))
                used += w;
        Assert.True(width - used >= JobTableColumns.MinNameWidth, $"Name gets {width - used} px at {width}");
    }
}
