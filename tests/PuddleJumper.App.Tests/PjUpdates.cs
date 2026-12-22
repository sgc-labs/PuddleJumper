// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using Sgc.Core;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's update as the tests walk it through its steps: nothing is asked of the internet, and no setup is started.</summary>
internal static class PjUpdates
{
    /// <summary>An update from <paramref name="running"/> to <paramref name="newest"/> that has not been looked for yet. Use inside <see cref="Sta.Run"/>.</summary>
    internal static UpdateStandIn StandIn(string running = "0.9.0", string newest = "0.9.1") => new(ReleaseCheck.Source, running, newest);

    /// <summary>The news of a copy that already found <paramref name="newest"/>.</summary>
    internal static ReleaseNews Found(string running = "0.9.0", string newest = "0.9.1")
    {
        UpdateStandIn update = StandIn(running, newest);
        update.GoTo(UpdateStep.Found);
        return new ReleaseNews(update.Update);
    }

    /// <summary>Waits until the line takes a click again: it passes over one that comes just after its links changed.</summary>
    internal static void Settle()
    {
        long from = Stopwatch.GetTimestamp();
        Assert.True(Sta.Until(() => Stopwatch.GetElapsedTime(from) >= UpdateNotice.SettleTime));
    }

    /// <summary>The news of a copy that knows of no newer version, on any thread.</summary>
    internal static ReleaseNews None() => new(UpdateStandIn.Nothing(ReleaseCheck.Source));
}
