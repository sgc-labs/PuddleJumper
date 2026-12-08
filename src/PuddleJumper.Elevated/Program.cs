// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;

namespace PuddleJumper.Elevated;

/// <summary>
/// Puddle Jumper's elevated helper. An installed app starts the elevated launcher, <c>PuddleJumper.Elevated.exe --pipe &lt;name&gt; --op &lt;operation&gt;</c>,
/// which starts this program as <c>PuddleJumper.Elevated.Helper.exe</c> with the same arguments (src\Sgc.Launcher, issue sgc-labs/Chappaai#183). The shared Main
/// does the checks and the talking; this supplies Puddle Jumper's allowlist, the operations in <see cref="SnowflakeOperations"/> (set up,
/// change the settings of, and remove a Snowflake proxy). Any other request is refused. The one other way in is
/// <c>--remove-for-uninstall</c>, which Windows Installer starts as the system when Puddle Jumper is removed (issue sgc-labs/Chappaai#222); it runs
/// <see cref="SnowflakeOperations.UninstallRemoval"/> and is refused unless it is the installed copy run as the system or an elevated administrator.
/// </summary>
internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        Sgc.Core.AppIdentity.Name = "Puddle Jumper";   // the library's sentences name the app they are in, and the library does not know which that is
        return Sgc.Core.ElevatedEntry.RunAsync(args, SnowflakeOperations.Allowlist, "PuddleJumper.App.exe", SnowflakeOperations.UninstallRemoval);
    }
}
