using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using N_m3u8DL_RE_GUI.Core.NativeBridge;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core.NativeBridge;

/// <summary>
/// Firefox runs a native host inside a Job object and kills the whole job when the host exits.
/// A GUI started with plain Process.Start is a member of that job and dies with the host, before
/// it can drain the capture inbox. These tests read job membership instead of killing anything:
/// this process joins a job that only permits breakaway, then asks the OS which children landed in it.
/// </summary>
public sealed class BreakawayLauncherTests : IDisposable
{
    private const uint JobObjectLimitBreakawayOk = 0x00000800;
    private const int JobObjectExtendedLimitInformation = 9;

    private readonly IntPtr _job;

    public BreakawayLauncherTests()
    {
        _job = CreateJobObject(IntPtr.Zero, null);
        var limits = new ExtendedLimits();
        limits.Basic.LimitFlags = JobObjectLimitBreakawayOk;
        var size = Marshal.SizeOf<ExtendedLimits>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(limits, buffer, false);
            Assert.True(SetInformationJobObject(_job, JobObjectExtendedLimitInformation, buffer, (uint)size), "SetInformationJobObject win32 error " + Marshal.GetLastWin32Error());
        }
        finally { Marshal.FreeHGlobal(buffer); }

        // Joining is for the life of this process and is harmless: the job restricts nothing.
        Assert.True(AssignProcessToJobObject(_job, Process.GetCurrentProcess().Handle),
            "could not nest the test process into a job, win32 error " + Marshal.GetLastWin32Error());
    }

    public void Dispose()
    {
        CloseHandle(_job);
    }

    private static string Ping => Path.Combine(Environment.SystemDirectory, "ping.exe");

    private static void KillProcess(int pid)
    {
        try { using var p = Process.GetProcessById(pid); p.Kill(); } catch { }
    }

    private bool IsInJob(int pid)
    {
        using var process = Process.GetProcessById(pid);
        Assert.True(IsProcessInJob(process.Handle, _job, out var inJob));
        return inJob;
    }

    [Fact]
    public void PlainProcessStartJoinsTheCallersJob()
    {
        // The control: proves this seam can see the bug the launcher exists to avoid.
        using var child = Process.Start(new ProcessStartInfo(Ping, "-n 30 127.0.0.1") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden })!;
        try { Assert.True(IsInJob(child.Id)); }
        finally { KillProcess(child.Id); }
    }

    [Fact]
    public void ALaunchedProcessLeavesTheCallersJob()
    {
        var pid = BreakawayLauncher.TryStart(Ping, "-n 30 127.0.0.1");
        Assert.NotNull(pid);
        try { Assert.False(IsInJob(pid!.Value), "the child is still in the host's job and would die with it"); }
        finally { KillProcess(pid!.Value); }
    }

    [Fact]
    public void ReportsFailureForAMissingExecutable()
    {
        Assert.Null(BreakawayLauncher.TryStart(Path.Combine(Path.GetTempPath(), "nre_missing_" + Guid.NewGuid().ToString("N") + ".exe")));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters { public ulong A, B, C, D, E, F; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateJobObject(IntPtr attributes, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll")]
    private static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool result);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
