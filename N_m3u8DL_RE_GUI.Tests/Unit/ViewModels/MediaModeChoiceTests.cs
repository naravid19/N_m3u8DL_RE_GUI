#nullable enable
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

public class MediaModeChoiceTests
{
    [Fact]
    public void InitialState_IsAllWithBothFlagsFalse()
    {
        var choice = new MediaModeChoice();
        Assert.Equal(MediaMode.All, choice.Mode);
        Assert.False(choice.AudioOnly);
        Assert.False(choice.SubtitlesOnly);
    }

    [Fact]
    public void SelectMode_AudioOnly_SetsAudioOnlyAndClearsSubtitles()
    {
        var choice = new MediaModeChoice();
        choice.SelectMode(MediaMode.AudioOnly);

        Assert.Equal(MediaMode.AudioOnly, choice.Mode);
        Assert.True(choice.AudioOnly);
        Assert.False(choice.SubtitlesOnly);
    }

    [Fact]
    public void SelectMode_SubtitlesOnly_SetsSubtitlesOnlyAndClearsAudio()
    {
        var choice = new MediaModeChoice();
        choice.SelectMode(MediaMode.AudioOnly);
        choice.SelectMode(MediaMode.SubtitlesOnly);

        Assert.Equal(MediaMode.SubtitlesOnly, choice.Mode);
        Assert.False(choice.AudioOnly);
        Assert.True(choice.SubtitlesOnly);
    }

    [Fact]
    public void SelectMode_All_ClearsBoth()
    {
        var choice = new MediaModeChoice();
        choice.SelectMode(MediaMode.AudioOnly);
        choice.SelectMode(MediaMode.All);

        Assert.Equal(MediaMode.All, choice.Mode);
        Assert.False(choice.AudioOnly);
        Assert.False(choice.SubtitlesOnly);
    }

    [Fact]
    public void SetAudioOnly_True_ClearsSubtitlesOnly()
    {
        var choice = new MediaModeChoice();
        choice.SetSubtitlesOnly(true);
        Assert.True(choice.SubtitlesOnly);

        choice.SetAudioOnly(true);
        Assert.True(choice.AudioOnly);
        Assert.False(choice.SubtitlesOnly);
        Assert.Equal(MediaMode.AudioOnly, choice.Mode);
    }

    [Fact]
    public void SetSubtitlesOnly_True_ClearsAudioOnly()
    {
        var choice = new MediaModeChoice();
        choice.SetAudioOnly(true);
        Assert.True(choice.AudioOnly);

        choice.SetSubtitlesOnly(true);
        Assert.False(choice.AudioOnly);
        Assert.True(choice.SubtitlesOnly);
        Assert.Equal(MediaMode.SubtitlesOnly, choice.Mode);
    }

    [Fact]
    public void Unchecking_ReturnsToAll()
    {
        var choice = new MediaModeChoice();
        choice.SetAudioOnly(true);
        choice.SetAudioOnly(false);

        Assert.False(choice.AudioOnly);
        Assert.False(choice.SubtitlesOnly);
        Assert.Equal(MediaMode.All, choice.Mode);

        choice.SetSubtitlesOnly(true);
        choice.SetSubtitlesOnly(false);

        Assert.False(choice.AudioOnly);
        Assert.False(choice.SubtitlesOnly);
        Assert.Equal(MediaMode.All, choice.Mode);
    }
}
