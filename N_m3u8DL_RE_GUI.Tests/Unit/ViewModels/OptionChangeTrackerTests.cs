#nullable enable
using System.Collections.Generic;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

public class OptionChangeTrackerTests
{
    private static OptionValue[] SampleDefaults() =>
    [
        new("TextBox_TmpDir", OptionSection.Download, string.Empty),
        new("CheckBox_Del", OptionSection.Download, "0"),
        new("TextBox_Max", OptionSection.Network, "12"),
        new("TextBox_Retry", OptionSection.Network, "7"),
        new("CheckBox_BypassCF", OptionSection.Cloudflare, "0"),
    ];

    [Fact]
    public void NothingChanged_WhenValuesEqualDefaults()
    {
        var tracker = new OptionChangeTracker();
        var defaults = SampleDefaults();
        tracker.SetDefaults(defaults);

        Assert.Empty(tracker.Changed(defaults));
        foreach (OptionSection section in System.Enum.GetValues<OptionSection>())
        {
            Assert.Equal(0, tracker.CountIn(section, defaults));
        }
    }

    [Fact]
    public void ChangedTextBox_CountsInItsSection()
    {
        var tracker = new OptionChangeTracker();
        tracker.SetDefaults(
        [
            new("TextBox_TmpDir", OptionSection.Download, string.Empty),
            new("TextBox_Max", OptionSection.Network, "32"),
            new("TextBox_Retry", OptionSection.Network, "7"),
            new("CheckBox_BypassCF", OptionSection.Cloudflare, "0"),
        ]);

        OptionValue[] current =
        [
            new("TextBox_TmpDir", OptionSection.Download, string.Empty),
            new("TextBox_Max", OptionSection.Network, "16"),
            new("TextBox_Retry", OptionSection.Network, "7"),
            new("CheckBox_BypassCF", OptionSection.Cloudflare, "0"),
        ];

        Assert.Equal(1, tracker.CountIn(OptionSection.Network, current));
        Assert.Equal(0, tracker.CountIn(OptionSection.Download, current));
        Assert.Equal(0, tracker.CountIn(OptionSection.Security, current));
        Assert.Equal(0, tracker.CountIn(OptionSection.Media, current));
        Assert.Equal(0, tracker.CountIn(OptionSection.Live, current));
        Assert.Equal(0, tracker.CountIn(OptionSection.Advanced, current));
        Assert.Equal(0, tracker.CountIn(OptionSection.Cloudflare, current));
        Assert.Equal(["TextBox_Max"], new HashSet<string>(tracker.Changed(current)));
    }

    [Fact]
    public void UnknownControl_IsNeverChanged()
    {
        var tracker = new OptionChangeTracker();
        tracker.SetDefaults(SampleDefaults());

        OptionValue[] current =
        [
            new("TextBox_TmpDir", OptionSection.Download, string.Empty),
            new("CheckBox_AudioOnly", OptionSection.Download, "1"),
            new("TextBox_Unknown", OptionSection.Advanced, "value"),
        ];

        Assert.Empty(tracker.Changed(current));
        Assert.Equal(0, tracker.CountIn(OptionSection.Download, current));
        Assert.Equal(0, tracker.CountIn(OptionSection.Advanced, current));
    }

    [Fact]
    public void ChangedValueRestored_IsNoLongerChanged()
    {
        var tracker = new OptionChangeTracker();
        tracker.SetDefaults(SampleDefaults());

        OptionValue[] edited =
        [
            new("TextBox_Max", OptionSection.Network, "16"),
        ];
        Assert.Contains("TextBox_Max", tracker.Changed(edited));
        Assert.Equal(1, tracker.CountIn(OptionSection.Network, edited));

        OptionValue[] restored =
        [
            new("TextBox_Max", OptionSection.Network, "12"),
        ];
        Assert.Empty(tracker.Changed(restored));
        Assert.Equal(0, tracker.CountIn(OptionSection.Network, restored));
    }

    [Fact]
    public void CountIn_CountsOnlyItsOwnSection()
    {
        var tracker = new OptionChangeTracker();
        tracker.SetDefaults(
        [
            new("TextBox_Max", OptionSection.Network, "12"),
            new("TextBox_CFReferer", OptionSection.Cloudflare, string.Empty),
            new("CheckBox_AutoRetry", OptionSection.Advanced, "1"),
        ]);

        OptionValue[] current =
        [
            new("TextBox_Max", OptionSection.Network, "24"),
            new("TextBox_CFReferer", OptionSection.Cloudflare, "https://example.com/"),
            new("CheckBox_AutoRetry", OptionSection.Advanced, "0"),
        ];

        Assert.Equal(1, tracker.CountIn(OptionSection.Network, current));
        Assert.Equal(1, tracker.CountIn(OptionSection.Cloudflare, current));
        Assert.Equal(1, tracker.CountIn(OptionSection.Advanced, current));
        Assert.Equal(0, tracker.CountIn(OptionSection.Download, current));
        Assert.Equal(3, tracker.Changed(current).Count);
    }
}
