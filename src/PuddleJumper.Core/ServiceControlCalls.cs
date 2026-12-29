// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PuddleJumper.Core;

internal enum ServiceRequest
{
    Start,
    Pause,
    Continue,

    /// <summary>Start, with the one argument the sharing program takes: it comes up stopped and keeps that.</summary>
    StartStopped,
}

/// <summary>An error of Windows that <see cref="SnowflakeServiceControl.ResultOf"/> has no result for.</summary>
/// <param name="Tried">Null: reading the service's state.</param>
/// <param name="At">In UTC.</param>
internal sealed record UnknownServiceError(ServiceRequest? Tried, int Error, DateTime At);

/// <summary>
/// Starts, pauses and continues a service through the service manager, so failures come back as Windows error numbers. Each call opens the
/// service with only the right it needs.
/// </summary>
internal static class ServiceControlCalls
{
    private const uint ScManagerConnect = 0x0001;       // SC_MANAGER_CONNECT
    private const uint ServiceStart = 0x0010;           // SERVICE_START
    private const uint ServicePauseContinue = 0x0040;   // SERVICE_PAUSE_CONTINUE
    private const int ControlPause = 2;                 // SERVICE_CONTROL_PAUSE
    private const int ControlContinue = 3;              // SERVICE_CONTROL_CONTINUE
    private const int StatusBytes = 28;                 // SERVICE_STATUS: seven 32-bit numbers

    /// <summary><c>startStoppedArg</c> in snowflake/host/choice.go.</summary>
    internal const string StartStoppedArgument = "stopped";

    /// <summary>0 if Windows accepted it, else Windows' error number.</summary>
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
    /// Whether this account may start and pause the service, by opening it with those rights and sending nothing: 0, or Windows' error
    /// number.
    /// </summary>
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
        internal static extern bool CloseServiceHandle(IntPtr handle);
    }
}
