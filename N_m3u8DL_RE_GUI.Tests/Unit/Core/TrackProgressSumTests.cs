#nullable enable
using N_m3u8DL_RE_GUI.Core;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

public class TrackProgressSumTests
{
    [Fact]
    public void OneTrack_KeepsTheNumbersOfTheEngine()
    {
        var (percent, metrics) = new TrackProgressSum().Add("Vid Kbps --- 7/1213 0.58% 4.42MB/765.13MB 4.27MBps 00:08:37");

        Assert.Equal(0, percent);
        Assert.Equal(new ConsoleOutputParser.ProgressMetrics("4.42MB", "765.13MB", "4.27MBps", "00:08:37"), metrics);
    }

    [Fact]
    public void ALiveRow_HasNoTotalButKeepsItsSpeed()
    {
        var (percent, metrics) = new TrackProgressSum().Add("Vid Kbps 00m08s/00m08s 554.45KB(*2) 3/4 Recording 75% 1.20MBps");

        Assert.Equal(75, percent);
        Assert.Equal(new ConsoleOutputParser.ProgressMetrics(null, null, "1.20MBps", null), metrics);
    }

    // A live recording waits at 100% until new parts are listed, so its number has to follow the engine down.
    [Fact]
    public void ALiveRecording_DoesNotStayAt100Percent()
    {
        var sum = new TrackProgressSum();
        Assert.Equal(100, sum.Add("Vid Kbps 00m08s/00m08s 514.06KB 4/4 Waiting 100% -").Percent);
        Assert.Equal(41, sum.Add("Vid Kbps 00m08s/00m20s 514.06KB 5/12 Recording 41% 1.20MBps").Percent);
        Assert.Equal(40, sum.Add("Vid Kbps 00m08s/00m22s 514.06KB 6/15 Recording 40% 1.20MBps").Percent);
    }

    // A retry finds the video on disk, so its first row may say 100% before the sound has a row.
    [Fact]
    public void ATrackThatShowsUpLater_CountsFromItsFirstRow()
    {
        var sum = new TrackProgressSum();
        Assert.Equal(100, sum.Add("Vid 640x360 | 900 Kbps | 25 --- 10/10 100.00% 1.00MB/1.00MB 0.00Bps 00:00:00").Percent);
        Assert.Equal(90, sum.Add("Aud 100 Kbps | eng | 2CH --- 0/10 0.00% - 0.00Bps --:--:--").Percent);
    }

    // HLS names no bit rate for these. Subtitles are done at once and must not look like half the job.
    [Fact]
    public void TracksWithoutABitRate_CountByTheirKind()
    {
        var sum = new TrackProgressSum();
        sum.Add("Vid 640x360 | 900 Kbps --- 0/10 0.00% - 0.00Bps --:--:--");
        sum.Add("Aud aud | English --- 0/10 0.00% - 0.00Bps --:--:--");

        Assert.Equal(0, sum.Add("Sub sub | English --- 1/1 100.00% 12.00KB/12.00KB - 00:00:00").Percent);
    }

    // The bit rate is the last field of the label here, where the state words follow it.
    [Fact]
    public void TheBitRate_CountsWhenItIsTheLastFieldToo()
    {
        var sum = new TrackProgressSum();
        sum.Add("Vid 640x360 | 300 Kbps Merging --- 100.00% 1.00MB - 00:00:00");

        Assert.Equal(75, sum.Add("Aud 100 Kbps --- 0/10 0.00% - 0.00Bps --:--:--").Percent);
    }

    // A playlist may give less than 1000 bits per second, which the engine prints as 0 Kbps.
    [Fact]
    public void ATrackWithABitRateOfZero_StillMovesTheBar()
    {
        Assert.Equal(40, new TrackProgressSum().Add("Vid 640x360 | 0 Kbps | 25 --- 4/10 40.00% 4.00MB/10.00MB 1.00MBps 00:00:06").Percent);
    }

    [Fact]
    public void TextThatIsNoTrack_IsReadAsItIs()
    {
        var sum = new TrackProgressSum();
        Assert.Equal(40, sum.Add("23:41:31 INFO : Downloading [####] 40/100 (40.0%)").Percent);
        Assert.Equal(10, sum.Add("23:41:32 INFO : Downloading [#] 10/100 (10.0%)").Percent);
    }
}
