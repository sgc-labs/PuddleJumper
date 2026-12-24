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
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);

        // what a screen reader walks: one element of that name, a button that says whether its text is open
        const string Name = "Learn more about the server", Open = "Show less about the server";
        AutomationPeer one = Assert.Single(Looks.ControlView(w), p => p.GetName() == Name);
        Assert.Equal(AutomationControlType.Button, one.GetAutomationControlType());
        Assert.True(one.IsKeyboardFocusable());
        IExpandCollapseProvider provider = Assert.IsAssignableFrom<IExpandCollapseProvider>(one.GetPattern(PatternInterface.ExpandCollapse));
        Assert.Equal(ExpandCollapseState.Collapsed, provider.ExpandCollapseState);
        Assert.Single(Looks.RawView(w), p => p.GetName() == Name && p.IsKeyboardFocusable());
        int stops = Looks.TabStops(w).Count;

        // opening it from the reader's side opens it, and the text that opens is a control of its own, not the name again
        provider.Expand();
        Looks.Settle(w);
        Assert.True(w.AHero.IsOpen);
        Assert.Equal(ExpandCollapseState.Expanded, provider.ExpandCollapseState);
        List<AutomationPeer> view = Looks.ControlView(w);
        Assert.Single(view, p => p.GetName() == Open);
        Assert.Single(view, p => p.GetName() == w.AHero.Details);
        Assert.InRange(Looks.TabStops(w).Count, stops, stops + 1);   // at most the area that scrolls now
        provider.Collapse();
        Assert.False(w.AHero.IsOpen);
        w.Close();
    });
}
