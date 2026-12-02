// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Midway.Core;

namespace PuddleJumper.Elevated;

/// <summary>
/// Puddle Jumper's elevated helper, started by the app as <c>PuddleJumper.Elevated.exe --pipe &lt;name&gt; --op &lt;operation&gt;</c>. The shared Main
/// does the checks and the talking; this supplies Puddle Jumper's allowlist, the operations in <see cref="SnowflakeOperations"/> (set up,
/// change the settings of, and remove a Snowflake proxy). Any other request is refused.
/// </summary>
internal static class Program
{
    private static Task<int> Main(string[] args) => ElevatedEntry.RunAsync(args, SnowflakeOperations.Allowlist, "PuddleJumper.App.exe");
}
