// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using PuddleJumper.Core;

namespace PuddleJumper.App;

/// <summary>
/// Whether this Windows account has started sharing before (<see cref="ProxyStatus.HasStarted"/>), or only stopped it
/// (<see cref="ProxyStatus.HasShared"/> is either). A removal of the app takes this away
/// (<see cref="SnowflakeOperations.UninstallRemoval"/>).
/// </summary>
internal static class SharedBefore
{
    private const int Started = 1, OnlyStopped = 2;

    private static int _known;   // once known it stays known while the app runs: it is asked with every look at sharing

    /// <summary>Whether it has started or stopped sharing. No when it cannot be read: what sharing means is then said again.</summary>
    internal static bool Read() => Known() != 0;

    /// <summary>No when it cannot be read: the question about Tor is then asked again.</summary>
    internal static bool ReadStarted() => Known() == Started;

    /// <summary>When Windows refuses, it holds until the app closes.</summary>
    internal static void RememberStarted() => Remember(Started);

    /// <summary>Does nothing when the account is known to have started sharing.</summary>
    internal static void RememberStopped()
    {
        if (!Read()) { Remember(OnlyStopped); }
    }

    private static int Known() => _known != 0 ? _known : _known = Read(Registry.CurrentUser);

    private static void Remember(int what)
    {
        if (_known == what) { return; }
        Remember(Registry.CurrentUser, what);
        _known = what;
    }

    /// <summary>0 for neither, or for anything else that stands there.</summary>
    internal static int Read(RegistryKey user)
    {
        ArgumentNullException.ThrowIfNull(user);
        try
        {
            using RegistryKey? key = user.OpenSubKey(SnowflakeOperations.PersonalKeyPath);
            return key?.GetValue(SnowflakeOperations.StartedSharingName) is int found and (Started or OnlyStopped) ? found : 0;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return 0; }
    }

    internal static void Remember(RegistryKey user, int what)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!PersonalWrites.Allowed) { return; }
        try
        {
            using RegistryKey key = user.CreateSubKey(SnowflakeOperations.PersonalKeyPath, writable: true);
            key.SetValue(SnowflakeOperations.StartedSharingName, what, RegistryValueKind.DWord);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { /* the words are then on show again after a restart of the app */ }
    }
}
