#nullable enable
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using N_m3u8DL_RE_GUI;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

public class SystemErrorDialogTests
{
    private const uint FailCriticalErrors = 1;
    private const int ProcessDefaultHardErrorMode = 12;

    [DllImport("kernel32.dll")]
    private static extern uint SetErrorMode(uint mode);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int what, out uint value, int size, IntPtr returned);

    // A half-removed Python has an exe without its DLL. Windows then opens "System Error" over the
    // browser and the program hangs until someone clicks OK, unless it inherited this mode.
    [Fact]
    public void AProgramThatCannotStart_OpensNoWindowsDialog()
    {
        var before = SetErrorMode(0);
        try
        {
            App.HideSystemErrorDialogs();
            using var child = Process.Start(new ProcessStartInfo("cmd.exe", "/k") { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true })!;
            try
            {
                Assert.Equal(0, NtQueryInformationProcess(child.Handle, ProcessDefaultHardErrorMode, out var showsDialogs, sizeof(uint), IntPtr.Zero));
                // The kernel keeps the flag inverted: a set bit means that dialogs are shown.
                Assert.Equal(0u, showsDialogs & FailCriticalErrors);
            }
            finally
            {
                child.Kill();
            }
        }
        finally
        {
            SetErrorMode(before);
        }
    }
}
