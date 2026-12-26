#nullable enable
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace N_m3u8DL_RE_GUI.Core.NativeBridge;

/// <summary>
/// Starts a process outside the caller's Job object.
///
/// Firefox on Windows runs a native host inside a Job object and kills the whole job when the
/// host exits. The host exits straight after queueing a capture, so a GUI it started with plain
/// Process.Start dies with it before the GUI can drain the inbox. Chrome does not do this, which
/// is why the same code worked there. CREATE_BREAKAWAY_FROM_JOB is the documented way out; it
/// needs CreateProcess because Process.Start cannot pass creation flags.
/// </summary>
public static class BreakawayLauncher
{
    private const uint CreateBreakawayFromJob = 0x01000000;

    /// <summary>
    /// Returns the new process id, or null if it could not be started this way: most likely the
    /// job does not permit breakaway. The caller should then fall back to an ordinary start.
    /// </summary>
    public static int? TryStart(string exePath, string arguments = "")
    {
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>() };
        var commandLine = new StringBuilder($"\"{exePath}\"");
        if (arguments.Length > 0)
            commandLine.Append(' ').Append(arguments);

        if (!CreateProcess(exePath, commandLine, IntPtr.Zero, IntPtr.Zero, false,
                CreateBreakawayFromJob, IntPtr.Zero, Path.GetDirectoryName(exePath), ref startup, out var info))
            return null;

        CloseHandle(info.hProcess);
        CloseHandle(info.hThread);
        return info.dwProcessId;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcess(
        string applicationName, StringBuilder commandLine,
        IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles,
        uint creationFlags, IntPtr environment, string? currentDirectory,
        ref StartupInfo startupInfo, out ProcessInformation processInformation);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
