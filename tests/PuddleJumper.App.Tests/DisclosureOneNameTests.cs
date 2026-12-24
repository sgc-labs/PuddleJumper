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
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A "Learn more" is one thing to a screen reader and to the keyboard (found on the packed 0.9.8 build): in every window that has one, the tree a reader walks holds exactly one
/// element of its name, that element is the button that opens and closes it (and says whether it is open), it is the only element of that name that can take the keyboard, and Tab stops on
/// it once. Before, the expander itself was a second element of the same name, a focusable group, so the name was read twice.
/// </summary>
public sealed partial class DisclosureOneNameTests
{
    private static readonly SnowflakeReading Running = new()
    {
        State = ProxyState.Running,
        ClientsNow = 3,
        NatType = "unrestricted",
        BrokerOk = true,
        BridgeOk = true,
        Version = "0.9.0",
        DayConnections = 5,
        PeriodConnections = 41,
        DayKB = 350,
        PeriodKB = 4600,
    };

    private static void ShowAndOpenAndClose(Window w, Expander expander, string name, params Button[] inside)
    {
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        Assert.True(expander.IsVisible, name + " is not on show, so there is nothing to read");

        // what a screen reader walks: one element of that name, and it is the button
        List<AutomationPeer> view = Looks.ControlView(w);
        AutomationPeer one = Assert.Single(view, p => p.GetName() == name);
        Assert.Equal(AutomationControlType.Button, one.GetAutomationControlType());
        Assert.True(one.IsKeyboardFocusable());
        IExpandCollapseProvider provider = Assert.IsAssignableFrom<IExpandCollapseProvider>(one.GetPattern(PatternInterface.ExpandCollapse));   // it still says opened or closed
        Assert.Equal(ExpandCollapseState.Collapsed, provider.ExpandCollapseState);

        // and nothing else of that name that the keyboard could be on, in the whole tree, hidden parts included
        Assert.Single(Looks.RawView(w), p => p.GetName() == name && p.IsKeyboardFocusable());
        Assert.DoesNotContain(view, p => p.GetName() == name && p.GetAutomationControlType() == AutomationControlType.Group);

        // one stop for the keyboard: the header, and nothing else in or on the expander
        List<IInputElement> stops = Looks.TabStops(w);
        _ = Assert.Single(stops, s => s is DependencyObject d && (ReferenceEquals(d, expander) || expander.IsAncestorOf(d)));

        // opening it from the reader's side opens it, and the text that opens is a control of its own, not the name again
        provider.Expand();
        Looks.Settle(w);
        Assert.True(expander.IsExpanded);
        Assert.Equal(ExpandCollapseState.Expanded, provider.ExpandCollapseState);
        Assert.Single(Looks.ControlView(w), p => p.GetName() == name);
        List<IInputElement> opened = [.. Looks.TabStops(w).Where(s => s is DependencyObject d && (ReferenceEquals(d, expander) || expander.IsAncestorOf(d)))];
        Assert.Equal(inside, opened.Skip(1));   // the header, then only the buttons that opened with it
        Assert.Same(stops.Single(s => s is DependencyObject d && expander.IsAncestorOf(d)), opened[0]);
        provider.Collapse();
        Assert.False(expander.IsExpanded);
        w.Close();
    }
}
