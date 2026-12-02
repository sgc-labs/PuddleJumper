// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Midway.Core;

namespace PuddleJumper.Elevated;

/// <summary>
/// Puddle Jumper's elevated helper. Started by the app as <c>PuddleJumper.Elevated.exe --pipe &lt;name&gt; --op &lt;operation&gt;</c>, it
/// first checks that its own folder and every parent can be changed by administrators only, then does the one operation over the pipe.
/// The operations (Snowflake setup, settings and removal) are added here as they are written; until then every request is refused.
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (!ElevatedHost.TryParseArgs(args, out string pipe, out string operation)) { return ElevatedHost.Refused; }
        string? self = Environment.ProcessPath;
        if (self is null || AdminOnly.CheckChain(self) is not null) { return ElevatedHost.Refused; }   // never run from a folder others can change
        Dictionary<string, IElevatedOperation> operations = [];   // the allowlist
        using CancellationTokenSource stop = new();
        return await ElevatedHost.RunAsync(pipe, operations, operation, stop.Token).ConfigureAwait(false);
    }
}