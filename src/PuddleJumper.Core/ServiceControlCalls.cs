// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PuddleJumper.Core;

/// <summary>What the person's own button asks the service to do.</summary>
internal enum ServiceRequest
{
    /// <summary>Start it.</summary>
    Start,

    /// <summary>Pause it.</summary>
    Pause,

    /// <summary>Continue it after a pause.</summary>
    Continue,
}

/// <summary>
/// Start, Pause and Continue, asked of Windows' service manager directly (sgc-labs/PuddleJumper#120), as the status is read (<see cref="WindowsServiceQuery"/>): no
/// child process, and the answer is Windows' own error number. Each call opens the service with only the right it needs (<c>SERVICE_START</c>, or
/// <c>SERVICE_PAUSE_CONTINUE</c>), which the service's own permissions give the person's account; nothing here asks for more. See Microsoft Learn:
/// <c>OpenSCManagerW</c>, <c>OpenServiceW</c>, <c>StartServiceW</c>, <c>ControlService</c>.
/// </summary>
internal static class ServiceControlCalls
{
    private const uint ScManagerConnect = 0x0001;       // SC_MANAGER_CONNECT
    private const uint ServiceStart = 0x0010;           // SERVICE_START
    private const uint ServicePauseContinue = 0x0040;   // SERVICE_PAUSE_CONTINUE
    private const int ControlPause = 2;                 // SERVICE_CONTROL_PAUSE
    private const int ControlContinue = 3;              // SERVICE_CONTROL_CONTINUE
    private const int StatusBytes = 28;                 // SERVICE_STATUS: seven 32-bit numbers

    /// <summary>Asks Windows; returns 0 when it accepted, else its error number (for <see cref="SnowflakeServiceControl.ResultOf"/>).</summary>
    /// <param name="service">The service's name.</param>
    /// <param name="request">What to ask.</param>
    internal static int Send(string service, ServiceRequest request)
    {
        ArgumentNullException.ThrowIfNull(service);
        using ServiceHandle manager = NativeMethods.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager.IsInvalid) { return Marshal.GetLastPInvokeError(); }
        using ServiceHandle handle = NativeMethods.OpenServiceW(manager, service, request == ServiceRequest.Start ? ServiceStart : ServicePauseContinue);
        if (handle.IsInvalid) { return Marshal.GetLastPInvokeError(); }
        bool accepted = request switch
        {
            ServiceRequest.Start => NativeMethods.StartServiceW(handle, 0, IntPtr.Zero),
            ServiceRequest.Pause => NativeMethods.ControlService(handle, ControlPause, new byte[StatusBytes]),
            _ => NativeMethods.ControlService(handle, ControlContinue, new byte[StatusBytes]),
        };
        return accepted ? 0 : Marshal.GetLastPInvokeError();
    }

    /// <summary>
    /// Whether this account may ask the service to start and to pause: opens it with those two rights and asks nothing. Returns 0 when Windows gives them, else its
    /// error number (5, access denied, is an account that was not given them).
    /// </summary>
    /// <param name="service">The service's name.</param>
    internal static int Rights(string service)
    {
        ArgumentNullException.ThrowIfNull(service);
        using ServiceHandle manager = NativeMethods.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager.IsInvalid) { return Marshal.GetLastPInvokeError(); }
        using ServiceHandle handle = NativeMethods.OpenServiceW(manager, service, ServiceStart | ServicePauseContinue);
        return handle.IsInvalid ? Marshal.GetLastPInvokeError() : 0;
    }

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

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ControlService(ServiceHandle service, int control, byte[] status);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseServiceHandle(IntPtr handle);
    }
}
