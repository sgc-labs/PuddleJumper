// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// Runs code as this account with every privilege taken out of its token, as the app runs, on the calling thread only. A test that
/// checks that Windows refuses this account a file needs it when the test process is elevated: the tests that set sharing up turn the
/// Backup privilege on for the whole process (<see cref="SafeFs.EnablePrivileges"/>), and while it is on Windows
/// grants read access to any file opened with backup semantics, whatever the file's permissions say. Unelevated, the token holds no
/// such privilege and this changes nothing. The token is a restricted copy of the process's own (CreateRestrictedToken with
/// DISABLE_MAX_PRIVILEGE), so the account, its groups and its integrity level stay the same.
/// </summary>
internal static class WithoutPrivileges
{
    /// <summary>Runs <paramref name="action"/> as this account with no privileges.</summary>
    public static T Run<T>(Func<T> action)
    {
        using SafeAccessTokenHandle token = RestrictedToken();
        return WindowsIdentity.RunImpersonated(token, action);
    }

    /// <summary>Runs <paramref name="action"/> as this account with no privileges; the impersonation flows into the tasks it starts.</summary>
    public static async Task<T> RunAsync<T>(Func<Task<T>> action)
    {
        using SafeAccessTokenHandle token = RestrictedToken();
        return await WindowsIdentity.RunImpersonatedAsync(token, action);
    }

    /// <summary>Whether the token the calling thread acts with (its own if impersonating, else the process's) has <paramref name="privilege"/> switched on.</summary>
    public static bool Enabled(string privilege)
    {
        if (!NativeMethods.LookupPrivilegeValueW(null, privilege, out long luid)) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
        using WindowsIdentity current = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        _ = NativeMethods.GetTokenInformation(current.AccessToken, TokenPrivilegesClass, IntPtr.Zero, 0, out int length);
        IntPtr buffer = Marshal.AllocHGlobal(length);
        try
        {
            if (!NativeMethods.GetTokenInformation(current.AccessToken, TokenPrivilegesClass, buffer, length, out _)) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
            int count = Marshal.ReadInt32(buffer);   // TOKEN_PRIVILEGES: a count, then LUID_AND_ATTRIBUTES of 12 bytes each
            for (int i = 0; i < count; i++)
            {
                IntPtr entry = buffer + 4 + (i * 12);
                if (Marshal.ReadInt64(entry) == luid) { return (Marshal.ReadInt32(entry, 8) & 0x2) != 0; }   // SE_PRIVILEGE_ENABLED
            }
            return false;   // not in the token at all
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private const int TokenPrivilegesClass = 3;   // TOKEN_INFORMATION_CLASS.TokenPrivileges

    private static SafeAccessTokenHandle RestrictedToken()
    {
        const uint Access = 0x1 | 0x2 | 0x4 | 0x8;   // TOKEN_ASSIGN_PRIMARY | TOKEN_DUPLICATE | TOKEN_IMPERSONATE | TOKEN_QUERY
        if (!NativeMethods.OpenProcessToken(NativeMethods.GetCurrentProcess(), Access, out SafeAccessTokenHandle process))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        using (process)
        {
            const uint DisableMaxPrivilege = 0x1;   // every privilege but SeChangeNotifyPrivilege is removed
            if (!NativeMethods.CreateRestrictedToken(process, DisableMaxPrivilege, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, IntPtr.Zero, out SafeAccessTokenHandle restricted))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            return restricted;
        }
    }

    private static class NativeMethods
    {
        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateRestrictedToken(
            SafeAccessTokenHandle existing, uint flags, uint disableSidCount, IntPtr sidsToDisable, uint deletePrivilegeCount,
            IntPtr privilegesToDelete, uint restrictedSidCount, IntPtr sidsToRestrict, out SafeAccessTokenHandle restricted);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool LookupPrivilegeValueW(string? system, string name, out long luid);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetTokenInformation(SafeAccessTokenHandle token, int infoClass, IntPtr info, int length, out int returned);
    }
}
