// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureOneNameTests
{
    [Fact]
    public void LearnMoreInTheMainWindowIsOneButton() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running with { ClientsNow = 0, BridgeOk = false, BridgeRetryAt = DateTimeOffset.Now.AddMinutes(20) }, DateTimeOffset.Now);
        ShowAndOpenAndClose(w, w.ALearn, "Learn more");
    });

    [Fact]
    public void PastMonthsInTheMainWindowIsOneButton() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running with { PastMonths = [new PastMonth(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 350, 12)] }, DateTimeOffset.Now);
        w.APastCopy.IsTabStop = false;   // what it opens has a button of its own, which is a stop of its own: the header is what is asked about here
        ShowAndOpenAndClose(w, w.APast, "Past months");
    });
}
