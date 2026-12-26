// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// The "Open Puddle Jumper when I sign in to Windows" setting: a per-user Run entry, which needs no admin rights. Only the installed copy
/// offers it.
/// </summary>
internal static class SignInStart
{
    /// <summary>
    /// Registry value under <see cref="ReleaseChoice.KeyPath"/> holding the last choice: 1 on, 0 off, absent until chosen. The Run entry
    /// alone cannot tell "never chosen" from "turned off". Setup reads this to show the choice.
    /// </summary>
    internal const string ValueName = SnowflakeOperations.StartAtSignInName;

    /// <summary>
    /// Arguments that make the program save the choice and exit without showing a window. First-install setup passes one of them, running
    /// as the user (sgc-shared's <c>SetupChoice</c>).
    /// </summary>
    internal const string OnArgument = "--start-at-sign-in=on", OffArgument = "--start-at-sign-in=off";

    /// <summary>
    /// The choice <paramref name="args"/> ask to be saved (<see cref="OnArgument"/>, <see cref="OffArgument"/>), or null when they ask for
    /// none.
    /// </summary>
    internal static bool? Asked(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Contains(OffArgument, StringComparer.Ordinal)) { return false; }
        return args.Contains(OnArgument, StringComparer.Ordinal) ? true : null;
    }

    /// <summary>Test replacement for <see cref="Read"/>; null in the app.</summary>
    internal static Func<bool?>? TestRead { get; set; }

    /// <summary>Test replacement for <see cref="Write"/>; null in the app.</summary>
    internal static Action<bool>? TestWrite { get; set; }

    private static StartWithWindows Entry => new(SnowflakeOperations.StartEntryName);

    /// <summary>Whether this copy may offer the choice: only the installed one.</summary>
    internal static bool Owns() => SignInEntry.Owns(Environment.ProcessPath, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));

    /// <summary>Whether Puddle Jumper starts when the person signs in; null when this copy does not offer the choice.</summary>
    internal static bool? Read()
    {
        if (TestRead is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.SignInStart);
        if (!Owns()) { return null; }
        try { return Entry.IsOn(); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    /// <summary>
    /// Turns it on once this account has started sharing for the first time, so the tray icon shows sharing status after a restart. Leaves
    /// it alone if this copy does not offer the choice, it is already on, or the user turned it off (in setup, Settings or Windows' Startup
    /// apps). If Windows refuses the write it stays off; sharing starts either way.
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
    /// Whether Windows' Startup apps switch is off for Puddle Jumper: the first byte of its value is odd (as sgc-shared's
    /// <see cref="StartWithWindows"/> reads it).
    /// </summary>
    private static bool SwitchedOffInWindows(RegistryKey user)
    {
        using RegistryKey? approved = user.OpenSubKey(StartWithWindows.ApprovedKeyPath);
        return approved?.GetValue(SnowflakeOperations.StartEntryName) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1;
    }

    /// <summary>
    /// Whether the user turned it off, here or in Windows' Startup apps. An unreadable choice counts as off, so nothing gets turned on.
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

    /// <summary>At each start the entry is written for where the program is now, by the installed copy where it may.</summary>
    internal static void Refresh(bool owns, Action refresh)
    {
        ArgumentNullException.ThrowIfNull(refresh);
        if (owns && PersonalWrites.Allowed) { refresh(); }
    }

    /// <summary>The logic of <see cref="TurnOnAfterFirstStart()"/> with injectable read and write, for tests.</summary>
    /// <param name="read">Whether it is on; null when this copy does not offer the choice.</param>
    /// <param name="write">Turns it on or off.</param>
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

    /// <summary>Turns it on or off, and keeps that as the person's choice. Throws what the registry throws when Windows refuses.</summary>
    internal static void Write(bool on)
    {
        if (TestWrite is { } fake) { fake(on); return; }
        RealPc.Counts.Reached(RealPcSeam.SignInStart);
        bool was = Entry.IsOn();
        Write(Registry.CurrentUser, on, Set, was);

        static void Set(bool on) => Entry.Set(on, Environment.ProcessPath ?? string.Empty);
    }

    /// <summary>The rule of <see cref="Write(bool)"/>, on the key given and with what writes the Run entry (for the tests).</summary>
    /// <param name="user">The person's own part of the registry.</param>
    /// <param name="on">The choice.</param>
    /// <param name="entry">Turns the Run entry on or off.</param>
    /// <param name="was">Whether it was on: it is turned back on or off when the choice cannot be kept. An off chosen in Windows' Startup
    /// apps comes back as no entry.</param>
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
