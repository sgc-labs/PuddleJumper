// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;

namespace PuddleJumper.Elevated;

/// <summary>
/// The shared Main does the checks and the pipe work; this supplies the allowlist in <see cref="SnowflakeOperations"/>. Windows Installer
/// also runs the helper as the system: with <c>--remove-for-uninstall</c> (<see cref="SnowflakeOperations.UninstallRemoval"/>, refused
/// unless it is the installed copy run as the system or an elevated administrator), and once an install or update has succeeded with
/// <c>--ready-for-install</c> (<see cref="SnowflakeOperations.InstallReady"/>, for the system alone).
/// </summary>
internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        LibraryNames.Give();   // the library's sentences name the app they are in, and the library does not know which that is
        return Sgc.Core.ElevatedEntry.RunAsync(args, SnowflakeOperations.Allowlist, "PuddleJumper.App.exe", SnowflakeOperations.UninstallRemoval, SnowflakeOperations.InstallReady);
    }
}
