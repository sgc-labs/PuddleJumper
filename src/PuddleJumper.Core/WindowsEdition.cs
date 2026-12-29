// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;

namespace PuddleJumper.Core;

/// <summary>Windows Home ignores the PC's local Group Policy store, where a Windows speed limit is kept.</summary>
public static class WindowsEdition
{
    /// <summary>Home editions all start with "Core" (EditionID under HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion).</summary>
    public static bool IsHome(string? editionId) => editionId is not null && editionId.StartsWith("Core", StringComparison.OrdinalIgnoreCase);

    /// <summary>False when Windows does not say.</summary>
    public static bool ThisPcIsHome()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return IsHome(key?.GetValue("EditionID") as string);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
