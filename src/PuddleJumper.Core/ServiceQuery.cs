// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>As numbers, so nothing depends on the PC's language.</summary>
/// <param name="State">1 stopped, 2 start pending, 3 stop pending, 4 running, 5 continue pending, 6 pause pending, 7 paused.</param>
/// <param name="ProcessId">0 when the service has no process.</param>
public sealed record ServiceStatus(int State, int ProcessId)
{
    /// <summary>It runs in a process of Windows that must never end.</summary>
    public bool InSystemProcess { get; init; }

    /// <summary>As sc.exe names it, or null for a number Windows does not document.</summary>
    public string? StateName => State switch
    {
        1 => "STOPPED",
        2 => "START_PENDING",
        3 => "STOP_PENDING",
        4 => "RUNNING",
        5 => "CONTINUE_PENDING",
        6 => "PAUSE_PENDING",
        7 => "PAUSED",
        _ => null,
    };
}

/// <summary>As Windows stores them.</summary>
/// <param name="StartCode">2 automatic, 3 manual, 4 disabled (0 and 1 are for drivers).</param>
/// <param name="Delayed">An automatic start waits until a while after Windows has started.</param>
public sealed record ServiceConfig(string ImagePath, int StartCode, bool Delayed)
{
    /// <summary>
    /// False only when Windows says the service has no identity of its own (service SID type none). Sharing's folder opens to nothing else,
    /// so such a service cannot share: Windows Installer puts a service back that way when a removal is undone.
    /// </summary>
    public bool HasIdentity { get; init; } = true;

    /// <summary>Set to run in a process of its own, not in one it shares with other services.</summary>
    public bool OwnProcess { get; init; } = true;

    /// <summary>As <c>sc config start=</c> takes it, or null for a type this does not know.</summary>
    public string? StartType => StartCode switch
    {
        2 => Delayed ? "delayed-auto" : "auto",
        3 => "demand",
        4 => "disabled",
        _ => null,
    };
}

/// <summary>Asks Windows' service functions, not sc.exe, whose output is translated on non-English Windows.</summary>
public interface IServiceQuery
{
    /// <summary>Null when there is no such service.</summary>
    /// <exception cref="Win32Exception">Windows would not say (for example access denied).</exception>
    ServiceStatus? Status(string name);

    /// <summary>Null when there is no such service.</summary>
    /// <exception cref="Win32Exception">Windows would not say (for example access denied).</exception>
    ServiceConfig? Config(string name);
}

/// <summary>sc.exe for every change to a service, and Windows' own answers for what a service is and does.</summary>
public interface IServiceManager : IScRunner, IServiceQuery
{
    /// <summary>True when Windows still knows the account by name: only then can somebody be told to sign in to it.</summary>
    bool KnowsAccount(string sid) => AppPeerRule.IsRealUser(sid);

    /// <summary>
    /// The service's own process, held (<see cref="ServiceProcessEnder.Hold"/>), or null when there is none to hold.
    /// </summary>
    IServiceProcess? HoldProcess(Func<int> number, bool mayEnd) => null;

    /// <summary>
    /// Ends what a stopped service left running (<see cref="ServiceProcessEnder.End"/>). False when something is still there.
    /// </summary>
    bool EndLeftOver(string name, string root, IServiceProcess? own) => true;
}

/// <summary>Changes go through System32's sc.exe and are judged by its exit code.</summary>
public sealed class WindowsServiceManager : IServiceManager
{
    private readonly ScExe _sc = new();
    private readonly WindowsServiceQuery _query = new();
    private readonly ServiceProcessEnder _ender = new();

    public Task<ScResult> RunAsync(IReadOnlyList<string> args, CancellationToken cancel) => _sc.RunAsync(args, cancel);

    public ServiceStatus? Status(string name) => _query.Status(name);

    public ServiceConfig? Config(string name) => _query.Config(name);

    /// <inheritdoc />
    public IServiceProcess? HoldProcess(Func<int> number, bool mayEnd) => _ender.Hold(number, mayEnd);

    /// <inheritdoc />
    public bool EndLeftOver(string name, string root, IServiceProcess? own) =>
        _ender.End(ServiceIdentity.Sid(name), root, Path.Join(root, ProxyStop.DataFolder), own);
}

/// <summary>Reads a service with query rights only, so any account that the service's permissions allow can.</summary>
public sealed class WindowsServiceQuery : IServiceQuery
{
    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryConfig = 0x0001;
    private const uint ServiceQueryStatus = 0x0004;
    private const uint ReadControl = 0x00020000;
    private const uint ServiceWin32OwnProcess = 0x0010;
    private const int DaclSecurityInformation = 4;
    private const int ScStatusProcessInfo = 0;
    private const int ServiceConfigDelayedAutoStartInfo = 3;
    private const int ServiceConfigServiceSidInfo = 5;
    private const int ErrorServiceDoesNotExist = 1060;
    private const int ErrorInsufficientBuffer = 122;
    private const int StatusProcessBytes = 36;   // SERVICE_STATUS_PROCESS: nine 32-bit numbers
    private const int MaxConfigBytes = 64 * 1024;   // QueryServiceConfigW never needs more than 8 KB
    private const int ConfigReads = 3;   // reads of the settings, each with the size the one before said it needs

    public ServiceStatus? Status(string name)
    {
        using SafeServiceHandle? service = Open(name, ServiceQueryStatus);
        if (service is null) { return null; }
        byte[] buffer = new byte[StatusProcessBytes];
        if (!NativeMethods.QueryServiceStatusEx(service, ScStatusProcessInfo, buffer, buffer.Length, out _)) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
        // dwCurrentState, dwProcessId, dwServiceFlags
        return new ServiceStatus(BitConverter.ToInt32(buffer, 4), BitConverter.ToInt32(buffer, 28))
        {
            InSystemProcess = BitConverter.ToInt32(buffer, 32) != 0,
        };
    }

    public ServiceConfig? Config(string name)
    {
        using SafeServiceHandle? service = Open(name, ServiceQueryConfig);
        if (service is null) { return null; }
        _ = NativeMethods.QueryServiceConfigW(service, IntPtr.Zero, 0, out int needed);
        int error = Marshal.GetLastPInvokeError();
        if (error != ErrorInsufficientBuffer) { throw new Win32Exception(error); }

        // they can grow between the size query and the read, as when an administrator edits the command line
        for (int attempt = 1; ; attempt++)
        {
            if (needed is <= 0 or > MaxConfigBytes) { throw new Win32Exception(ErrorInsufficientBuffer); }
            IntPtr buffer = Marshal.AllocHGlobal(needed);
            try
            {
                if (NativeMethods.QueryServiceConfigW(service, buffer, needed, out int more))
                {
                    QueryServiceConfig config = Marshal.PtrToStructure<QueryServiceConfig>(buffer);
                    string image = config.BinaryPathName == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUni(config.BinaryPathName) ?? string.Empty;
                    return new ServiceConfig(image, (int)config.StartType, Delayed(service))
                    {
                        HasIdentity = HasIdentity(service),
                        OwnProcess = config.ServiceType == ServiceWin32OwnProcess,
                    };
                }

                error = Marshal.GetLastPInvokeError();
                if (error != ErrorInsufficientBuffer || attempt == ConfigReads) { throw new Win32Exception(error); }
                needed = more;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    /// <summary>The service's DACL as SDDL, or null when there is no such service.</summary>
    /// <exception cref="Win32Exception">Windows did not say, for example because this account may not read them.</exception>
    public static string? Rules(string name)
    {
        using SafeServiceHandle? service = Open(name, ReadControl);
        if (service is null) { return null; }
        byte[] rules = [];
        for (int attempt = 1; ; attempt++)
        {
            if (NativeMethods.QueryServiceObjectSecurity(service, DaclSecurityInformation, rules, rules.Length, out int needed))
            {
                return new RawSecurityDescriptor(rules, 0).GetSddlForm(AccessControlSections.Access);
            }
            int error = Marshal.GetLastPInvokeError();
            if (error != ErrorInsufficientBuffer || attempt > ConfigReads || needed is <= 0 or > MaxConfigBytes) { throw new Win32Exception(error); }
            rules = new byte[needed];
        }
    }

    private static bool Delayed(SafeServiceHandle service)
    {
        byte[] info = new byte[4];   // SERVICE_DELAYED_AUTO_START_INFO: one BOOL
        if (!NativeMethods.QueryServiceConfig2W(service, ServiceConfigDelayedAutoStartInfo, info, info.Length, out _)) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
        return BitConverter.ToInt32(info, 0) != 0;
    }

    private static bool HasIdentity(SafeServiceHandle service)
    {
        byte[] info = new byte[4];   // SERVICE_SID_INFO: one DWORD, 0 for none
        return !NativeMethods.QueryServiceConfig2W(service, ServiceConfigServiceSidInfo, info, info.Length, out _) || BitConverter.ToInt32(info, 0) != 0;
    }

    /// <summary>Null when there is no such service.</summary>
    private static SafeServiceHandle? Open(string name, uint rights)
    {
        ArgumentNullException.ThrowIfNull(name);
        using SafeServiceHandle manager = NativeMethods.OpenSCManagerW(null, null, ScManagerConnect);
        if (manager.IsInvalid) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
        SafeServiceHandle service = NativeMethods.OpenServiceW(manager, name, rights);
        if (!service.IsInvalid) { return service; }
        int error = Marshal.GetLastPInvokeError();
        service.Dispose();
        return error == ErrorServiceDoesNotExist ? null : throw new Win32Exception(error);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryServiceConfig
    {
        public uint ServiceType;
        public uint StartType;
        public uint ErrorControl;
        public IntPtr BinaryPathName;
        public IntPtr LoadOrderGroup;
        public uint TagId;
        public IntPtr Dependencies;
        public IntPtr ServiceStartName;
        public IntPtr DisplayName;
    }

    private static class NativeMethods
    {
        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryServiceObjectSecurity(SafeServiceHandle service, int what, byte[] buffer, int size, out int needed);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeServiceHandle OpenSCManagerW(string? machine, string? database, uint access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeServiceHandle OpenServiceW(SafeServiceHandle manager, string name, uint access);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryServiceStatusEx(SafeServiceHandle service, int level, byte[] buffer, int size, out int needed);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryServiceConfigW(SafeServiceHandle service, IntPtr buffer, int size, out int needed);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryServiceConfig2W(SafeServiceHandle service, int level, byte[] buffer, int size, out int needed);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseServiceHandle(IntPtr handle);
    }

    private sealed class SafeServiceHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeServiceHandle()
            : base(ownsHandle: true)
        {
        }

        protected override bool ReleaseHandle() => NativeMethods.CloseServiceHandle(handle);
    }
}

/// <summary>A service's own identity (its service SID), worked out as Windows does.</summary>
public static class ServiceIdentity
{
    /// <summary>
    /// S-1-5-80 plus the SHA-1 of the upper-cased name (UTF-16), as five little-endian 32-bit numbers. Only plain names (ASCII letters,
    /// digits, '_' and '-') are accepted, so upper-casing here matches Windows.
    /// </summary>
    /// <exception cref="ArgumentException">The name is not a plain service name.</exception>
    public static string Sid(string serviceName)
    {
        _ = SnowflakeServiceCommands.CheckedName(serviceName);
#pragma warning disable CA5350 // SHA-1 is how Windows names a service's SID; it protects nothing here
        byte[] hash = SHA1.HashData(Encoding.Unicode.GetBytes(serviceName.ToUpperInvariant()));
#pragma warning restore CA5350
        StringBuilder sid = new("S-1-5-80");
        for (int i = 0; i < 5; i++) { _ = sid.Append('-').Append(BinaryPrimitives.ReadUInt32LittleEndian(hash.AsSpan(i * 4)).ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        return sid.ToString();
    }
}
