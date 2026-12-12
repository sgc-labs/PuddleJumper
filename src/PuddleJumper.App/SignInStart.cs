// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>Settings' "Start when I sign in" (#95): the person's own Run entry, which needs no permission. Only the installed copy offers it (#68).</summary>
internal static class SignInStart
{
    /// <summary>What every window a test builds answers for <see cref="Read"/>; null in the app (issue #1).</summary>
    internal static Func<bool?>? TestRead { get; set; }

    /// <summary>What every window a test builds does for <see cref="Write"/>; null in the app (issue #1).</summary>
    internal static Action<bool>? TestWrite { get; set; }

    private static StartWithWindows Entry => new(SnowflakeOperations.StartEntryName);

    /// <summary>Whether this copy may offer the choice: only the installed one.</summary>
    private static bool Owns() => SignInEntry.Owns(Environment.ProcessPath, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));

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
    /// having to find the setting first. A copy that does not offer the choice, or a person for whom it is already on, is left as it is; Settings turns it off. Windows
    /// refusing the write leaves it off, as before, and sharing itself is set up either way.
    /// </summary>
    /// <returns>True when it was turned on here.</returns>
    internal static bool TurnOnAfterSetUp() => TurnOnAfterSetUp(Read, Write);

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

    /// <summary>Turns it on or off. Throws what the registry throws when Windows refuses.</summary>
    internal static void Write(bool on)
    {
        if (TestWrite is { } fake) { fake(on); return; }
        RealPc.Counts.Reached(RealPcSeam.SignInStart);
        Entry.Set(on, Environment.ProcessPath ?? string.Empty);
    }
}
