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

namespace PuddleJumper.Setup;

/// <summary>
/// The account signed in to this Windows session, to tell when the setup was run as another one ("Run as administrator" in a standard account, with an
/// administrator's password). "Open Puddle Jumper" then starts the app as the signed-in person, not as the setup's own account
/// (<see cref="Sgc.Core.UnelevatedShell"/>), so the setup's own token says nothing about what that person can do (sgc-labs/PuddleJumper#201).
/// </summary>
internal static class SignedInAccount
{
    private const int CurrentSession = -1;   // WTS_CURRENT_SESSION
    private const int UserName = 5;          // WTS_INFO_CLASS.WTSUserName
    private const int DomainName = 7;        // WTS_INFO_CLASS.WTSDomainName

    /// <summary>True when Windows names a signed-in account and it is not the one this program runs as.</summary>
    internal static bool IsAnotherThanThisProcess() => IsAnother(Read(DomainName), Read(UserName), Environment.UserDomainName, Environment.UserName);

    /// <summary>False when Windows names nobody, so an account it cannot read is never taken for another.</summary>
    internal static bool IsAnother(string? signedInDomain, string? signedInName, string processDomain, string processName) =>
        !string.IsNullOrEmpty(signedInName) && !string.IsNullOrEmpty(signedInDomain)
        && !(string.Equals(signedInName, processName, StringComparison.OrdinalIgnoreCase) && string.Equals(signedInDomain, processDomain, StringComparison.OrdinalIgnoreCase));

    private static string? Read(int information)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, CurrentSession, information, out IntPtr text, out _)) { return null; }
        try { return Marshal.PtrToStringUni(text); }
        finally { WTSFreeMemory(text); }
    }

    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, int information, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void WTSFreeMemory(IntPtr memory);
}
