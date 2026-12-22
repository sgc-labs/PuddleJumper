// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using PuddleJumper.Core;

namespace PuddleJumper.App;

/// <summary>
/// Whether this Windows account has started or stopped sharing before (<see cref="ProxyStatus.HasShared"/>), kept with the person's other choices.
/// A removal of the app takes it away with them (<see cref="SnowflakeOperations.UninstallRemoval"/>).
/// </summary>
internal static class SharedBefore
{
    private static bool _yes;   // once yes it stays yes while the app runs: it is asked with every look at sharing

    /// <summary>Whether it has. When it cannot be read, no: what sharing means is then said again.</summary>
    internal static bool Read() => _yes || (_yes = Read(Registry.CurrentUser));

    /// <summary>The rule of <see cref="Read()"/>, on the key given (for the tests).</summary>
    internal static bool Read(RegistryKey user)
    {
        ArgumentNullException.ThrowIfNull(user);
        try
        {
            using RegistryKey? key = user.OpenSubKey(SnowflakeOperations.PersonalKeyPath);
            return key?.GetValue(SnowflakeOperations.StartedSharingName) is 1;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    /// <summary>Remembers that it has. When Windows refuses, it holds until the app closes.</summary>
    internal static void Remember()
    {
        if (_yes) { return; }
        Remember(Registry.CurrentUser);
        _yes = true;
    }

    /// <summary>The rule of <see cref="Remember()"/>, on the key given (for the tests).</summary>
    internal static void Remember(RegistryKey user)
    {
        ArgumentNullException.ThrowIfNull(user);
        try
        {
            using RegistryKey key = user.CreateSubKey(SnowflakeOperations.PersonalKeyPath, writable: true);
            key.SetValue(SnowflakeOperations.StartedSharingName, 1, RegistryValueKind.DWord);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { /* the words are then on show again after a restart of the app */ }
    }
}
