// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;

namespace PuddleJumper.Elevated;

/// <summary>
/// Elevated helper for Puddle Jumper. The elevated launcher starts it with the same <c>--pipe</c> and <c>--op</c> arguments.
/// The shared Main does the checks and the pipe work; this supplies the allowlist in <see cref="SnowflakeOperations"/>.
/// Windows Installer also runs it with <c>--remove-for-uninstall</c> as the system. That path runs
/// <see cref="SnowflakeOperations.UninstallRemoval"/> and is refused unless it is the installed copy run as the system or an elevated administrator.
/// Once an install or update has succeeded it runs it with <c>--ready-for-install</c>: <see cref="SnowflakeOperations.InstallReady"/>, for the system alone.
/// </summary>
internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        LibraryNames.Give();   // the library's sentences name the app they are in, and its speed limit, and the library does not know which those are
        return Sgc.Core.ElevatedEntry.RunAsync(args, SnowflakeOperations.Allowlist, "PuddleJumper.App.exe", SnowflakeOperations.UninstallRemoval, SnowflakeOperations.InstallReady);
    }
}
