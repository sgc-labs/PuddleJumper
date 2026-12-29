// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// Removes the per-user copy that the 0.8.0 beta's installer left in this person's profile. The setup window cleans up only for the person
/// who ran it; this covers everybody else who opened the beta. <see cref="VelopackLeftovers.RemoveForThisPerson"/> takes only the beta's
/// exact layout, never through a link, and nothing as SYSTEM or with an administrator's full token.
/// </summary>
internal static class EarlierBetaLeftovers
{
    /// <summary>The name of the beta's folder in %LOCALAPPDATA% and of its log (<c>SetupWording.Facts.EarlierVelopackAppId</c>).</summary>
    internal const string BetaAppId = "PuddleJumper";

    /// <param name="remove">Takes the beta's id and a log, and returns what it removed.</param>
    /// <returns>Null when nothing started. The task never fails: errors are caught and logged.</returns>
    internal static Task? Start(bool installedCopy, Func<string, Action<string>, IReadOnlyList<string>> remove, Action<string> log)
    {
        if (!installedCopy) { return null; }
        return Task.Run(() =>
        {
            try { remove(BetaAppId, log); }
            catch (Exception ex) { Say(log, "earlier per-user copy: not removed (" + ex.GetType().Name + ": " + ex.Message + ")"); }
        });
    }

    /// <summary>To the debugger, never to a file.</summary>
    internal static void TraceLine(string line) => Trace.WriteLine("Puddle Jumper: " + line);

    private static void Say(Action<string> log, string line)
    {
        try { log(line); } catch (Exception) { /* nothing to say it with: the app carries on */ }
    }
}
