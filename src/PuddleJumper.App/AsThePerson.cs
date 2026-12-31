// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// Opens a web page, Settings page or file as the person, never as administrator. A copy that could not start again without administrator
/// rights carries on with them (<see cref="StartOutcome.SayRestartFailed"/>), and a browser it started directly would have them too.
/// </summary>
internal static class AsThePerson
{
    /// <summary>
    /// Always null: a shell start gives no process. Throws <see cref="InvalidOperationException"/> if the shell could not open it. A
    /// timed-out start counts as opened, since it may still open.
    /// </summary>
    internal static Process? Start(ProcessStartInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        string arguments = info.ArgumentList.Count > 0 ? UnelevatedShell.CommandLine(info.ArgumentList) : info.Arguments;
        ShellStartResult result = UnelevatedShell.Open(info.FileName, arguments);
        return result.Outcome is ShellStartOutcome.Started or ShellStartOutcome.TimedOut ? null : throw new InvalidOperationException(result.Detail);
    }
}
