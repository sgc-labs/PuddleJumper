// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// Opens a web page, a Settings page or a file as the person signed in, never with administrator rights: the app's link buttons, through the family's one
/// starter (sgc-shared's <c>UnelevatedShell.Open</c>). The app runs without them, but a copy that could not start again without them carries on with them
/// (<see cref="StartOutcome.SayRestartFailed"/>, <see cref="StartOutcome.SayStillElevated"/>), and a browser it started would have them too. In the shape of
/// <see cref="Process.Start(ProcessStartInfo)"/>, so the windows that take a start for their tests take this.
/// </summary>
internal static class AsThePerson
{
    /// <summary>
    /// Opens <see cref="ProcessStartInfo.FileName"/> with its arguments. Returns null: a start through the desktop's shell gives no process. Throws
    /// <see cref="InvalidOperationException"/> when it was not opened, as <see cref="Process.Start(ProcessStartInfo)"/> does for a start it cannot make. A start
    /// handed to the shell with no answer yet counts as opened: it may still open, so saying it was not could be untrue.
    /// </summary>
    internal static Process? Start(ProcessStartInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        string arguments = info.ArgumentList.Count > 0 ? UnelevatedStart.CommandLine(info.ArgumentList) : info.Arguments;
        ShellStartResult result = UnelevatedShell.Open(info.FileName, arguments);
        return result.Outcome is ShellStartOutcome.Started or ShellStartOutcome.TimedOut ? null : throw new InvalidOperationException(result.Detail);
    }
}
