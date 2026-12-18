// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// Opens a web page, Settings page or file for the app's link buttons as the signed-in user, never as administrator,
/// through sgc-shared's <c>UnelevatedShell.Open</c>. The app normally runs without administrator rights, but a copy that
/// could not start again without them carries on with them (<see cref="StartOutcome.SayRestartFailed"/>,
/// <see cref="StartOutcome.SayStillElevated"/>), and a browser it started directly would have them too.
/// Matches <see cref="Process.Start(ProcessStartInfo)"/> so windows can take a fake start in tests.
/// </summary>
internal static class AsThePerson
{
    /// <summary>
    /// Opens <see cref="ProcessStartInfo.FileName"/> with its arguments and returns null, because a shell start gives no process.
    /// Throws <see cref="InvalidOperationException"/> if the shell could not open it. A timed-out start counts as opened, since it may still open.
    /// </summary>
    internal static Process? Start(ProcessStartInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        string arguments = info.ArgumentList.Count > 0 ? UnelevatedStart.CommandLine(info.ArgumentList) : info.Arguments;
        ShellStartResult result = UnelevatedShell.Open(info.FileName, arguments);
        return result.Outcome is ShellStartOutcome.Started or ShellStartOutcome.TimedOut ? null : throw new InvalidOperationException(result.Detail);
    }
}
