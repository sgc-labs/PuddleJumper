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
/// A "Learn more" is one thing to a screen reader and to the keyboard (issue #24, found on the packed 0.9.8 build): in every window that has one, the tree a reader walks holds exactly one
/// element of its name, that element is the button that opens and closes it (and says whether it is open), it is the only element of that name that can take the keyboard, and Tab stops on
/// it once. Before, the expander itself was a second element of the same name, a focusable group, so the name was read twice.
/// </summary>
public sealed class DisclosureOneNameTests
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

    private static void ShowAndOpenAndClose(Window w, Expander expander, string name)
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
        Assert.Single(Looks.TabStops(w), s => s is DependencyObject d && (ReferenceEquals(d, expander) || expander.IsAncestorOf(d)));
        provider.Collapse();
        Assert.False(expander.IsExpanded);
        w.Close();
    }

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

    [Fact]
    public void LegalAndWhatIsSharedInAboutIsOneButton() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        ShowAndOpenAndClose(w, w.ASmallPrint, "Legal, and what is shared");
    });

    [Fact]
    public void ExactlyWhatIsSharedInTheSetupNoticeIsOneButton() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        ShowAndOpenAndClose(w, w.AExact, SetupNotice.ExactlyHeader);
    });

    [Fact]
    public void LearnMoreInAQuestionIsOneButton() => Sta.Run(() =>
    {
        ConfirmCopy withMore = ConfirmCopies.All.First(c => !string.IsNullOrWhiteSpace(c.More));
        ConfirmWindow w = new(PuddleJumper.App.MainWindow.AppName, withMore);
        ShowAndOpenAndClose(w, w.AMore, "Learn more");
    });
}
