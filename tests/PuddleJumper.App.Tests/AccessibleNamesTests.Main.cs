// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class AccessibleNamesTests
{
    private static PjMain MainWith(SnowflakeReading? reading, Action<PjMain>? more = null)
    {
        PjMain w = new();
        if (reading is null) { w.NoteNotInstalled(); }
        w.Apply(reading, DateTimeOffset.Now);
        w.ALearn.IsExpanded = true;
        more?.Invoke(w);
        return w;
    }

    private static IEnumerable<(string Name, Func<Window> Make)> MainWindows()
    {
        yield return ("main, not set up", () => MainWith(null));
        yield return ("main, ready", () => MainWith(Reading(ProxyState.Running)));
        yield return ("main, helping", () => MainWith(Reading(ProxyState.Running, people: 3)));
        yield return ("main, stricter network", () => MainWith(Reading(ProxyState.Running, nat: "moderate")));
        yield return ("main, past months", () => MainWith(Reading(ProxyState.Running) with { PastMonths = [new PastMonth(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 350, 12)] }, w =>
        {
            w.APast.IsExpanded = true;
            w.APastCopy.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));   // and what it says when it has copied
        }));
        yield return ("main, paused", () => MainWith(Reading(ProxyState.PausedByUser)));
        yield return ("main, warning", () => MainWith(Reading(ProxyState.Running, brokerOk: false)));
        yield return ("main, problem", () => MainWith(Reading(ProxyState.Error)));
    }
}
