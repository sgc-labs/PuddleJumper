// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App;

/// <summary>
/// Which copy of Puddle Jumper may own the sign-in entry (#68): only the installed one, <c>Program Files\PuddleJumper\current\PuddleJumper.App.exe</c>.
/// Any other copy (a build, a test run, a copy in Downloads) neither offers Settings' "Open Puddle Jumper when I sign in" nor points an entry that is
/// already there at itself: such a copy may be deleted afterwards, leaving the entry starting nothing, and the removal from Windows' list of apps takes
/// away only an entry naming the installed program (sgc-labs/Chappaai#310).
/// </summary>
internal static class SignInEntry
{
    /// <summary>The installed program's file name.</summary>
    internal const string ProgramName = "PuddleJumper.App.exe";

    /// <summary>True when <paramref name="exePath"/> is the installed program, so this copy may offer the choice and keep the entry pointing at itself.</summary>
    /// <param name="exePath">The program this copy runs as (<see cref="Environment.ProcessPath"/>; a copy run through dotnet.exe gives that one).</param>
    /// <param name="programFiles">Windows' Program Files folder.</param>
    internal static bool Owns(string? exePath, string? programFiles)
    {
        if (string.IsNullOrWhiteSpace(exePath) || string.IsNullOrWhiteSpace(programFiles) || !Path.IsPathFullyQualified(exePath)) { return false; }
        if (!string.Equals(Path.GetFileName(exePath), ProgramName, StringComparison.OrdinalIgnoreCase)) { return false; }
        string? folder;
        try { folder = Path.GetDirectoryName(Path.GetFullPath(exePath)); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        return folder is not null && AppUninstall.IsInstalledCopy(folder, programFiles);
    }
}
