// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>Settings' "Open Puddle Jumper when I sign in" (#95): the person's own Run entry, which needs no permission. Only the installed copy offers it (#68).</summary>
internal static class SignInStart
{
    /// <summary>
    /// The value, in the person's key (<see cref="ReleaseChoice.KeyPath"/>), that keeps what they last chose: 1 on, 0 off, none until they choose. The Run entry alone
    /// cannot tell "never chosen" from "turned off", and setup reads this to show their choice.
    /// </summary>
    internal const string ValueName = SnowflakeOperations.StartAtSignInName;

    /// <summary>
    /// The arguments that make this program save the choice and end, showing nothing: what a first install's setup starts it with, as the person (the setup window's
    /// "Open Puddle Jumper when I sign in" under Options, sgc-shared's <c>SetupChoice</c>).
    /// </summary>
    internal const string OnArgument = "--start-at-sign-in=on", OffArgument = "--start-at-sign-in=off";

    /// <summary>The choice <paramref name="args"/> ask to be saved (<see cref="OnArgument"/>, <see cref="OffArgument"/>), or null when they ask for none.</summary>
    internal static bool? Asked(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Contains(OffArgument, StringComparer.Ordinal)) { return false; }
        return args.Contains(OnArgument, StringComparer.Ordinal) ? true : null;
    }

    /// <summary>What every window a test builds answers for <see cref="Read"/>; null in the app (issue #1).</summary>
    internal static Func<bool?>? TestRead { get; set; }

    /// <summary>What every window a test builds does for <see cref="Write"/>; null in the app (issue #1).</summary>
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
    /// Turns it on once sharing is set up (#158): the person who set sharing up then finds Puddle Jumper in the tray after a restart, saying how sharing is going, without
    /// having to find the setting first. A copy that does not offer the choice, a person for whom it is already on, or one who turned it off (in setup, in Settings or in Windows' Startup apps)
    /// is left as it is. Windows refusing the write leaves it off, as before, and sharing itself is set up either way.
    /// </summary>
    /// <returns>True when it was turned on here.</returns>
    internal static bool TurnOnAfterSetUp() => !Refused() && TurnOnAfterSetUp(Read, Write);

    private static bool Refused()
    {
        if (TestRead is not null) { return false; }
        RealPc.Counts.Reached(RealPcSeam.SignInStart);
        return Refused(Registry.CurrentUser);
    }

    /// <summary>Whether Windows' Startup apps switch is off for Puddle Jumper: the first byte of its value is odd (as sgc-shared's <see cref="StartWithWindows"/> reads it).</summary>
    private static bool SwitchedOffInWindows(RegistryKey user)
    {
        using RegistryKey? approved = user.OpenSubKey(StartWithWindows.ApprovedKeyPath);
        return approved?.GetValue(SnowflakeOperations.StartEntryName) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1;
    }

    /// <summary>Whether the person turned it off, here or in Windows' own list of startup apps, by the key given (for the tests). A choice that cannot be read counts as off: nothing is turned on.</summary>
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

    /// <summary>The rule of <see cref="TurnOnAfterSetUp()"/>, with what reads and writes the entry given (for the tests).</summary>
    /// <param name="read">Whether it is on; null when this copy does not offer the choice.</param>
    /// <param name="write">Turns it on or off.</param>
    internal static bool TurnOnAfterSetUp(Func<bool?> read, Action<bool> write)
    {
        if (read() is not false) { return false; }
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
        Write(Registry.CurrentUser, on, () => Entry.Set(on, Environment.ProcessPath ?? string.Empty));
    }

    /// <summary>The rule of <see cref="Write(bool)"/>, on the key given and with what writes the Run entry (for the tests).</summary>
    internal static void Write(RegistryKey user, bool on, Action entry)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(entry);
        entry();   // first: setup takes the kept choice as the sign that the save is done
        using RegistryKey key = user.CreateSubKey(ReleaseChoice.KeyPath, writable: true);
        key.SetValue(ValueName, on ? 1 : 0, RegistryValueKind.DWord);
    }
}
