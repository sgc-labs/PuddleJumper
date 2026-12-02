// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Principal;
using Midway.Core;

namespace PuddleJumper.Elevated;

/// <summary>
/// Puddle Jumper's elevated helper. Started by the app as <c>PuddleJumper.Elevated.exe --pipe &lt;name&gt; --op &lt;operation&gt;</c>, it
/// first checks that its own folder and every parent can be changed by administrators only, then does the one operation over the pipe.
/// The operations are the allowlist in <see cref="SnowflakeOperations"/> (setup, settings and removal); any other request is refused.
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (!ElevatedHost.TryParseArgs(args, out string pipe, out string operation)) { return ElevatedHost.Refused; }
        string? self = Environment.ProcessPath;
        if (self is null || AdminOnly.CheckChain(self) is not null) { return ElevatedHost.Refused; }   // never run from a folder others can change
        using (WindowsIdentity me = WindowsIdentity.GetCurrent())
        {
            if (!new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator)) { return ElevatedHost.Refused; }   // only ever with administrator rights
        }
        IReadOnlyDictionary<string, IElevatedOperation> operations;
        try { operations = SnowflakeOperations.Allowlist(Path.GetDirectoryName(self)!); }
        catch (InvalidOperationException) { return ElevatedHost.Refused; }   // Windows' records of the folders are odd: do nothing   // the allowlist: nothing else is ever done
        using CancellationTokenSource stop = new();
        return await ElevatedHost.RunAsync(pipe, operations, operation, stop.Token).ConfigureAwait(false);
    }
}