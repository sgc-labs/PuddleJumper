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

    /// <summary>Turns it on or off. Throws what the registry throws when Windows refuses.</summary>
    internal static void Write(bool on)
    {
        if (TestWrite is { } fake) { fake(on); return; }
        RealPc.Counts.Reached(RealPcSeam.SignInStart);
        Entry.Set(on, Environment.ProcessPath ?? string.Empty);
    }
}
