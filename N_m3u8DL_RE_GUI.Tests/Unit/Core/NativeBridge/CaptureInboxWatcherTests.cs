using System;
using System.IO;
using System.Threading;
using N_m3u8DL_RE_GUI.Core.NativeBridge;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core.NativeBridge;

[Collection(N_m3u8DL_RE_GUI.Tests.Fixtures.WallClockCollection.Name)]
public sealed class CaptureInboxWatcherTests : IDisposable
{
    private readonly string _dir;
    private readonly CaptureInbox _inbox;

    public CaptureInboxWatcherTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "nre_inbox_watcher_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_dir);
        _inbox = new CaptureInbox(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private FileSystemWatcher CreateWatcher()
    {
        return new FileSystemWatcher(_dir, "*.json")
        {
            NotifyFilter = NotifyFilters.FileName,
            EnableRaisingEvents = true
        };
    }

    [Fact]
    public void FileMoveRenamedFiresInsteadOfCreated()
    {
        using var watcher = CreateWatcher();

        var createdFired = new ManualResetEventSlim(false);
        var renamedFired = new ManualResetEventSlim(false);

        watcher.Created += (_, _) => createdFired.Set();
        watcher.Renamed += (_, _) => renamedFired.Set();

        _inbox.Write("test payload");

        bool created = createdFired.Wait(TimeSpan.FromMilliseconds(500));
        bool renamed = renamedFired.Wait(TimeSpan.FromSeconds(10));

        Assert.False(created, "Created does not fire when file is moved from .tmp to .json");
        Assert.True(renamed, "Renamed fires when file is moved from .tmp to .json");
    }

    [Fact]
    public void WatcherTriggersWhenSubscribedToBothCreatedAndRenamed()
    {
        using var watcher = CreateWatcher();

        var triggerFired = new ManualResetEventSlim(false);

        watcher.Created += (_, _) => triggerFired.Set();
        watcher.Renamed += (_, _) => triggerFired.Set();

        _inbox.Write("test payload");

        bool triggered = triggerFired.Wait(TimeSpan.FromSeconds(10));
        Assert.True(triggered, "Inbox write must trigger watcher when subscribed to Created + Renamed");
    }
}
