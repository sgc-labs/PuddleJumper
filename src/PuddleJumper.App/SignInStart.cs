// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>"Open Puddle Jumper when I sign in to Windows": a Run entry of the person's own. Only the installed copy offers it.</summary>
internal static class SignInStart
{
    /// <summary>
    /// The last choice, under <see cref="ReleaseChoice.KeyPath"/>: 1 on, 0 off, absent until chosen. The Run entry alone cannot tell "never
    /// chosen" from "turned off". Setup reads this too.
    /// </summary>
    internal const string ValueName = SnowflakeOperations.StartAtSignInName;

    /// <summary>
    /// Save the choice and exit without a window. The setup starts the program with one of these as the person (sgc-shared's
    /// <c>SetupChoice</c>).
    /// </summary>
    internal const string OnArgument = "--start-at-sign-in=on", OffArgument = "--start-at-sign-in=off";

    internal static bool? Asked(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Contains(OffArgument, StringComparer.Ordinal)) { return false; }
        return args.Contains(OnArgument, StringComparer.Ordinal) ? true : null;
    }

    internal static Func<bool?>? TestRead { get; set; }

    internal static Action<bool>? TestWrite { get; set; }

    private static StartWithWindows Entry => new(SnowflakeOperations.StartEntryName);

    internal static bool Owns() => SignInEntry.Owns(Environment.ProcessPath, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));

    /// <summary>Null when this copy does not offer the choice.</summary>
    internal static bool? Read()
    {
        if (TestRead is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.SignInStart);
        if (!Owns()) { return null; }
        try { return Entry.IsOn(); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    /// <summary>
    /// Turns it on once this account has started sharing for the first time, so the tray icon is there after a restart; never when the
    /// person turned it off (in setup, Settings or Windows' Startup apps). If Windows refuses, it stays off.
    /// </summary>
    /// <returns>True when it was turned on here.</returns>
    internal static bool TurnOnAfterFirstStart() => !Refused() && TurnOnAfterFirstStart(Read, Write);

    private static bool Refused()
    {
        if (TestRead is not null) { return false; }
        RealPc.Counts.Reached(RealPcSeam.SignInStart);
        return Refused(Registry.CurrentUser);
    }

    /// <summary>
    /// Windows' Startup apps switch is off when the first byte of its value is odd, as <see cref="StartWithWindows"/> reads it.
    /// </summary>
    private static bool SwitchedOffInWindows(RegistryKey user)
    {
        using RegistryKey? approved = user.OpenSubKey(StartWithWindows.ApprovedKeyPath);
        return approved?.GetValue(SnowflakeOperations.StartEntryName) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1;
    }

    /// <summary>
    /// Whether the person turned it off, here or in Windows. An unreadable choice counts as off, so nothing gets turned on.
    /// </summary>
    internal static bool Refused(RegistryKey user)
    {
        ArgumentNullException.ThrowIfNull(user);
        try
        {
            using RegistryKey? key = user.OpenSubKey(ReleaseChoice.KeyPath);
            return (key?.GetValue(ValueName) is int value && value == 0) || SwitchedOffInWindows(user);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }

    /// <summary>The program may have moved since the entry was written.</summary>
    internal static void Refresh(bool owns, Action refresh)
    {
        ArgumentNullException.ThrowIfNull(refresh);
        if (owns && PersonalWrites.Allowed) { refresh(); }
    }

    /// <param name="read">Null when this copy does not offer the choice.</param>
    internal static bool TurnOnAfterFirstStart(Func<bool?> read, Action<bool> write)
    {
        if (!PersonalWrites.Allowed || read() is not false) { return false; }
        try
        {
            write(true);
            return true;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    /// <summary>Keeps it as the person's choice too. Throws what the registry throws when Windows refuses.</summary>
    internal static void Write(bool on)
    {
        if (TestWrite is { } fake) { fake(on); return; }
        RealPc.Counts.Reached(RealPcSeam.SignInStart);
        bool was = Entry.IsOn();
        Write(Registry.CurrentUser, on, Set, was);

        static void Set(bool on) => Entry.Set(on, Environment.ProcessPath ?? string.Empty);
    }

    /// <param name="was">The entry goes back to this when the choice cannot be kept. An off chosen in Windows' Startup apps comes back as
    /// no entry.</param>
    internal static void Write(RegistryKey user, bool on, Action<bool> entry, bool was)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(entry);
        entry(on);   // first: setup takes the kept choice as the sign that the save is done
        try
        {
            using RegistryKey key = user.CreateSubKey(ReleaseChoice.KeyPath, writable: true);
            key.SetValue(ValueName, on ? 1 : 0, RegistryValueKind.DWord);
        }
        catch (Exception e) when (IsRefusal(e))
        {
            try { if (was != on) { entry(was); } }
            catch (Exception undo) when (IsRefusal(undo)) { }   // the first refusal is the one to tell
            throw;
        }
    }

    private static bool IsRefusal(Exception e) => e is System.Security.SecurityException or UnauthorizedAccessException or IOException;
}
