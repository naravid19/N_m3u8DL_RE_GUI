#nullable enable
using System.Collections.Generic;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

public class JobOutputViewerViewModelTests
{
    private static DownloadJob CreateJob(string id, string name, string? command = null) =>
        new(id, JobKind.Engine, name, (_, _) => Task.FromResult(JobOutcome.Succeeded)) { Command = command };

    [Fact]
    public void SelectJob_ShowsThatJobsNameAndCommand()
    {
        var vm = new JobOutputViewerViewModel();
        var first = CreateJob("j1", "first-job", "engine.exe https://cdn.example.com/first.m3u8");
        var second = CreateJob("j2", "second-job", "engine.exe https://cdn.example.com/second.m3u8");

        vm.SelectJob(first);
        Assert.Same(first, vm.SelectedJob);
        Assert.Equal("first-job", vm.SelectedJobName);
        Assert.Equal("engine.exe https://cdn.example.com/first.m3u8", vm.CommandText);

        vm.SelectJob(second);
        Assert.Equal("second-job", vm.SelectedJobName);
        Assert.Equal("engine.exe https://cdn.example.com/second.m3u8", vm.CommandText);
    }

    [Fact]
    public void SelectJob_NullOrJobWithoutCommand_GivesEmptyStrings()
    {
        var vm = new JobOutputViewerViewModel();
        vm.SelectJob(CreateJob("j1", "no-command"));
        Assert.Equal("no-command", vm.SelectedJobName);
        Assert.Equal(string.Empty, vm.CommandText);

        vm.SelectJob(null);
        Assert.Null(vm.SelectedJob);
        Assert.Equal(string.Empty, vm.SelectedJobName);
        Assert.Equal(string.Empty, vm.CommandText);
    }

    [Fact]
    public void SelectJob_RaisesChangeForWhatTheViewerBinds()
    {
        var vm = new JobOutputViewerViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectJob(CreateJob("j1", "clip", "engine.exe https://cdn.example.com/c.m3u8"));

        Assert.Contains(nameof(JobOutputViewerViewModel.SelectedJobName), changed);
        Assert.Contains(nameof(JobOutputViewerViewModel.CommandText), changed);
    }

    [Fact]
    public void SelectJob_KeepsTheChosenTabAndCollapseState()
    {
        var vm = new JobOutputViewerViewModel();
        vm.SelectTab(OutputViewerTab.Command);
        vm.ToggleCollapse();

        vm.SelectJob(CreateJob("j1", "clip", "engine.exe https://cdn.example.com/c.m3u8"));

        Assert.True(vm.IsCommandTab);
        Assert.True(vm.IsCollapsed);
    }

    [Fact]
    public void SelectTab_SwitchesTheFlags()
    {
        var vm = new JobOutputViewerViewModel();
        Assert.True(vm.IsLogTab);
        Assert.False(vm.IsCommandTab);

        vm.SelectTab(OutputViewerTab.Command);
        Assert.False(vm.IsLogTab);
        Assert.True(vm.IsCommandTab);

        vm.SelectTab(OutputViewerTab.Log);
        Assert.True(vm.IsLogTab);
        Assert.False(vm.IsCommandTab);
    }

    [Fact]
    public void GetTextToCopy_FollowsTheActiveTab()
    {
        var vm = new JobOutputViewerViewModel();
        vm.SelectJob(CreateJob("j1", "copy", "engine.exe https://cdn.example.com/live.m3u8"));
        const string log = "Segment 1 ok\nSegment 2 ok\n";

        Assert.Equal(log, vm.GetTextToCopy(log));

        vm.SelectTab(OutputViewerTab.Command);
        Assert.Equal("engine.exe https://cdn.example.com/live.m3u8", vm.GetTextToCopy(log));
    }

    [Fact]
    public void ToggleCollapse_FlipsStateAndChevron()
    {
        var vm = new JobOutputViewerViewModel();
        Assert.False(vm.IsCollapsed);
        Assert.Equal("Icon.ExpandMore", vm.CollapseIconKey);

        vm.ToggleCollapse();
        Assert.True(vm.IsCollapsed);
        Assert.Equal("Icon.ExpandLess", vm.CollapseIconKey);

        vm.ToggleCollapse();
        Assert.False(vm.IsCollapsed);
        Assert.Equal("Icon.ExpandMore", vm.CollapseIconKey);
    }
}
