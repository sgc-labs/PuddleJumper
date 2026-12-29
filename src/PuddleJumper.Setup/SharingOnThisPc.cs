// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PuddleJumper.Setup;

/// <summary>What the setup can see of sharing on this PC, as it starts and as a page opens, so its pages say only what is true.</summary>
internal enum SharingOnThisPc
{
    /// <summary>Windows would not say. The pages use words true either way.</summary>
    Unknown,

    /// <summary>There is no sharing service: Puddle Jumper is not installed, or its last step could not put sharing in.</summary>
    None,

    /// <summary>
    /// The service is there and shares nothing: a person stopped it, it was never started, it is switched off, or it did not start.
    /// </summary>
    Stopped,

    /// <summary>The service is running or starting.</summary>
    Running,

    /// <summary>
    /// The service is there with no record that Puddle Jumper made it: another app's, which the removal leaves, or an early Puddle
    /// Jumper's.
    /// </summary>
    NotKnownOurs,

    /// <summary>
    /// Running though switched off, as a removal leaves it whose stop the sharing program did not obey: a restart of Windows ends it.
    /// </summary>
    DidNotClose,
}

/// <summary>
/// Reads the sharing service's state with the rights any account has, before anything is elevated. Which app made the service is the record
/// on its own key in the registry (PuddleJumper.Core's RegistryServiceRecords). A person's stop shows as a paused service
/// (snowflake/host/service_windows.go). It cannot see a pause of sharing's own (battery, limited data), which lives inside the program. The
/// app reads the same service the same way (PuddleJumper.Core's ServiceQuery); the setup does not compile Core in.
/// </summary>
internal static class SharingService
{
    /// <summary>The service's name, as PuddleJumper.Core's SnowflakeProxy.ServiceName (RemovalTruthTests checks they match).</summary>
    internal const string Name = "SgcSnowflake";

    /// <summary>
    /// The record on the service's key, as PuddleJumper.Core's RegistryServiceRecords (RemovalTruthTests checks they match).
    /// </summary>
    internal const string RecordName = "SgcApp", RecordValue = "PuddleJumper";

    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryStatus = 0x0004;
    private const int ErrorServiceDoesNotExist = 1060;
    private const int StatusBytes = 28;   // SERVICE_STATUS: seven 32-bit numbers
    private const int Stopped = 1;   // SERVICE_STOPPED
    private const int Paused = 7;    // SERVICE_PAUSED
    private const int Disabled = 4;   // SERVICE_DISABLED

    /// <summary>The state now. Never throws: anything Windows will not say is <see cref="SharingOnThisPc.Unknown"/>.</summary>
    internal static SharingOnThisPc Read()
    {
        IntPtr manager = IntPtr.Zero;
        IntPtr service = IntPtr.Zero;
        try
        {
            manager = NativeMethods.OpenSCManagerW(null, null, ScManagerConnect);
            if (manager == IntPtr.Zero) { return SharingOnThisPc.Unknown; }
            service = NativeMethods.OpenServiceW(manager, Name, ServiceQueryStatus);
            if (service == IntPtr.Zero) { return Marshal.GetLastWin32Error() == ErrorServiceDoesNotExist ? SharingOnThisPc.None : SharingOnThisPc.Unknown; }
            byte[] status = new byte[StatusBytes];
            if (!NativeMethods.QueryServiceStatus(service, status)) { return SharingOnThisPc.Unknown; }
            int state = BitConverter.ToInt32(status, 4);   // dwCurrentState
            return Of(state, RecordOf(Registry.LocalMachine), IsSwitchedOff(Registry.LocalMachine));
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return SharingOnThisPc.Unknown;
        }
        finally
        {
            if (service != IntPtr.Zero) { _ = NativeMethods.CloseServiceHandle(service); }
            if (manager != IntPtr.Zero) { _ = NativeMethods.CloseServiceHandle(manager); }
        }
    }

    /// <summary>
    /// What Windows' number for a service's state means here. One on its way to another state may still be helping someone, so it counts as
    /// running.
    /// </summary>
    /// <param name="ours">Whether the service carries Puddle Jumper's record; without it nothing is said of who is being helped.</param>
    /// <param name="switchedOff">Whether Windows would not start it again.</param>
    internal static SharingOnThisPc Of(int state, bool ours, bool switchedOff = false) => !ours ? SharingOnThisPc.NotKnownOurs
        : state is Stopped or Paused ? SharingOnThisPc.Stopped
        : switchedOff ? SharingOnThisPc.DidNotClose : SharingOnThisPc.Running;

    /// <summary>Whether the service's key under <paramref name="hive"/> says Puddle Jumper made it. False when it cannot be read.</summary>
    internal static bool RecordOf(RegistryKey hive) =>
        ValueOf(hive, RecordName) is string app && string.Equals(app, RecordValue, StringComparison.Ordinal);

    /// <summary>Whether the service's key under <paramref name="hive"/> says it is switched off. False when it cannot be read.</summary>
    internal static bool IsSwitchedOff(RegistryKey hive) => ValueOf(hive, "Start") is Disabled;

    private static object? ValueOf(RegistryKey hive, string value)
    {
        try
        {
            using RegistryKey? key = hive.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Name);
            return key?.GetValue(value);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return null;
        }
    }

    private static class NativeMethods
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr OpenSCManagerW(string? machine, string? database, uint access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr OpenServiceW(IntPtr manager, string name, uint access);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryServiceStatus(IntPtr service, byte[] status);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseServiceHandle(IntPtr handle);
    }
}
