// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// Removes, at each start of the installed copy, the small per-user copy the 0.8.0 beta's installer left in the profile of whoever
/// opens the app (#142). The setup window removes it only for the person who ran it; this covers everyone else on the PC who opened the beta,
/// the next time they open Puddle Jumper. The work is <see cref="VelopackLeftovers.RemoveForThisPerson"/>'s, the same code the setup window runs:
/// only the beta's exact layout, never through a link, and nothing at all when this program runs as SYSTEM or with an administrator's full token.
/// It runs on a worker thread, so it never holds up the window, and nothing it meets ends or stops the app. It keeps no state: once the files are
/// gone each later start finds nothing and does nothing. What it did is written only to the debugger's output (<see cref="Trace"/>), so it adds
/// no file of its own to the profile.
/// </summary>
internal static class EarlierBetaLeftovers
{
    /// <summary>The 0.8.0 beta's id: the name of its folder in %LOCALAPPDATA% and of its log (<c>SetupWording.Facts.EarlierVelopackAppId</c>).</summary>
    internal const string BetaAppId = "PuddleJumper";

    /// <summary>Starts the removal on a worker thread, only for the copy installed in Program Files.</summary>
    /// <param name="remove">Takes the beta's id and a log, and returns what it removed. Tests pass a fake profile.</param>
    /// <returns>The running task, or null when nothing started. The task never fails: errors are caught and logged.</returns>
    internal static Task? Start(bool installedCopy, Func<string, Action<string>, IReadOnlyList<string>> remove, Action<string> log)
    {
        if (!installedCopy) { return null; }
        return Task.Run(() =>
        {
            try { remove(BetaAppId, log); }
            catch (Exception ex) { Say(log, "earlier per-user copy: not removed (" + ex.GetType().Name + ": " + ex.Message + ")"); }
        });
    }

    /// <summary>The app's own log for this: the debugger's output, never a file.</summary>
    internal static void TraceLine(string line) => Trace.WriteLine("Puddle Jumper: " + line);

    private static void Say(Action<string> log, string line)
    {
        try { log(line); } catch (Exception) { /* nothing to say it with: the app carries on */ }
    }
}
