// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Elevated;

/// <summary>
/// Puddle Jumper's elevated helper, started by the app as <c>PuddleJumper.Elevated.exe --pipe &lt;name&gt; --op &lt;operation&gt;</c>. The shared Main
/// does the checks and the talking; this supplies Puddle Jumper's allowlist, the operations in <see cref="SnowflakeOperations"/> (set up,
/// change the settings of, and remove a Snowflake proxy). Any other request is refused. The one other way in is
/// <c>--remove-for-uninstall</c>, which Windows Installer starts as the system when Puddle Jumper is removed (issue #222); it runs
/// <see cref="SnowflakeOperations.UninstallRemoval"/> and is refused unless it is the installed copy run as the system or an elevated administrator.
/// </summary>
internal static class Program
{
    private static Task<int> Main(string[] args) => ElevatedEntry.RunAsync(args, SnowflakeOperations.Allowlist, "PuddleJumper.App.exe", SnowflakeOperations.UninstallRemoval);
}
