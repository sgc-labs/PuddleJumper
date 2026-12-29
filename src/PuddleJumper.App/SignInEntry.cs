// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App;

/// <summary>
/// Only the installed copy may own the sign-in entry. Any other (a build, a copy in Downloads) may be deleted later and leave an entry that
/// starts nothing, and a removal takes away only an entry that names the installed program.
/// </summary>
internal static class SignInEntry
{
    internal const string ProgramName = "PuddleJumper.App.exe";

    /// <param name="exePath">The program this copy runs as; a copy run through dotnet.exe gives that one.</param>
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
