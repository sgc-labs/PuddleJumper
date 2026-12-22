// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Microsoft.Win32.SafeHandles;

namespace PuddleJumper.Core;

/// <summary>What the person's own button asks the service to do.</summary>
internal enum ServiceRequest
{
    Start,
    Pause,
    Continue,

    /// <summary>Start, with the one argument the sharing program takes: it comes up stopped and keeps that (the person's Stop sharing while it was not running).</summary>
    StartStopped,
}

/// <summary>
/// Starts, pauses and continues a Windows service by calling the service manager directly, like <see cref="WindowsServiceQuery"/> does for status.
/// No child process is run, and failures come back as Windows error numbers. Each call opens the service with only the right it needs
/// (<c>SERVICE_START</c> or <c>SERVICE_PAUSE_CONTINUE</c>), which the service's permissions grant to the user's account.
/// </summary>
internal static class ServiceControlCalls
{
    private const uint ScManagerConnect = 0x0001;       // SC_MANAGER_CONNECT
    private const uint ServiceStart = 0x0010;           // SERVICE_START
    private const uint ServicePauseContinue = 0x0040;   // SERVICE_PAUSE_CONTINUE
    private const int ControlPause = 2;                 // SERVICE_CONTROL_PAUSE
    private const int ControlContinue = 3;              // SERVICE_CONTROL_CONTINUE
    private const int StatusBytes = 28;                 // SERVICE_STATUS: seven 32-bit numbers

    /// <summary>The start argument of <see cref="ServiceRequest.StartStopped"/>: the sharing program's <c>startStoppedArg</c> (snowflake/host/choice.go). It takes no other.</summary>
    internal const string StartStoppedArgument = "stopped";

    /// <summary>Sends the request. Returns 0 if Windows accepted it, else the Windows error number (see <see cref="SnowflakeServiceControl.ResultOf"/>).</summary>
    internal static int Send(string service, ServiceRequest request)
    {
        ArgumentNullException.ThrowIfNull(service);
        using ServiceHandle manager = NativeMethods.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager.IsInvalid) { return Marshal.GetLastPInvokeError(); }
        using ServiceHandle handle = NativeMethods.OpenServiceW(manager, service, request is ServiceRequest.Start or ServiceRequest.StartStopped ? ServiceStart : ServicePauseContinue);
        if (handle.IsInvalid) { return Marshal.GetLastPInvokeError(); }
        bool accepted = request switch
        {
            ServiceRequest.Start => NativeMethods.StartServiceW(handle, 0, IntPtr.Zero),
            // The first string is the service's name and the arguments follow it (Microsoft Learn, StartServiceW, lpServiceArgVectors).
            ServiceRequest.StartStopped => NativeMethods.StartServiceW(handle, 2, [service, StartStoppedArgument]),
            ServiceRequest.Pause => NativeMethods.ControlService(handle, ControlPause, new byte[StatusBytes]),
            _ => NativeMethods.ControlService(handle, ControlContinue, new byte[StatusBytes]),
        };
        return accepted ? 0 : Marshal.GetLastPInvokeError();
    }

    /// <summary>
    /// Checks whether this account may start and pause the service, by opening it with those rights without sending a request.
    /// Returns 0 if allowed, else the Windows error number (5 means access denied).
    /// </summary>
    internal static int Rights(string service)
    {
        ArgumentNullException.ThrowIfNull(service);
        using ServiceHandle manager = NativeMethods.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager.IsInvalid) { return Marshal.GetLastPInvokeError(); }
        using ServiceHandle handle = NativeMethods.OpenServiceW(manager, service, ServiceStart | ServicePauseContinue);
        return handle.IsInvalid ? Marshal.GetLastPInvokeError() : 0;
    }

    /// <summary>The service's rules (its access list, as SDDL), or null when Windows does not give them to this account. Everyone signed in may read them.</summary>
    internal static string? Rules(string service)
    {
        ArgumentNullException.ThrowIfNull(service);
        using ServiceHandle manager = NativeMethods.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager.IsInvalid) { return null; }
        using ServiceHandle handle = NativeMethods.OpenServiceW(manager, service, ReadControl);
        if (handle.IsInvalid) { return null; }
        _ = NativeMethods.QueryServiceObjectSecurity(handle, DaclInformation, [], 0, out int needed);
        if (needed is <= 0 or > MaxRules) { return null; }
        byte[] descriptor = new byte[needed];
        if (!NativeMethods.QueryServiceObjectSecurity(handle, DaclInformation, descriptor, needed, out _)) { return null; }
        try { return new RawSecurityDescriptor(descriptor, 0).GetSddlForm(AccessControlSections.Access); }
        catch (ArgumentException) { return null; }
    }

    private const uint ReadControl = 0x00020000;   // READ_CONTROL
    private const int DaclInformation = 4;         // DACL_SECURITY_INFORMATION
    private const int MaxRules = 64 * 1024;

    private sealed class ServiceHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public ServiceHandle()
            : base(ownsHandle: true)
        {
        }

        protected override bool ReleaseHandle() => NativeMethods.CloseServiceHandle(handle);
    }

    private static class NativeMethods
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern ServiceHandle OpenSCManagerW(string? machine, string? database, uint access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern ServiceHandle OpenServiceW(ServiceHandle manager, string name, uint access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool StartServiceW(ServiceHandle service, int argumentCount, IntPtr arguments);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool StartServiceW(ServiceHandle service, int argumentCount, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] arguments);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ControlService(ServiceHandle service, int control, byte[] status);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryServiceObjectSecurity(ServiceHandle service, int information, byte[] descriptor, int size, out int needed);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseServiceHandle(IntPtr handle);
    }
}
