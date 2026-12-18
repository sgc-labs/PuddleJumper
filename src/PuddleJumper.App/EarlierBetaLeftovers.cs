// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// At each start of the installed copy, removes the per-user copy the 0.8.0 beta's installer left in this user's profile.
/// The setup window cleans up only for the person who ran it; this covers every other user who opened the beta.
/// <see cref="VelopackLeftovers.RemoveForThisPerson"/> does the work: only the beta's exact layout, never through a link,
/// and nothing when running as SYSTEM or with an administrator's full token.
/// Runs on a worker thread so it never delays the window, and nothing it meets stops or ends the app.
/// Keeps no state: once the files are gone, later starts do nothing. Results go only to <see cref="Trace"/>, so it adds no file to the profile.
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
