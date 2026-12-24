// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjConnections = PuddleJumper.App.ConnectionsWindow;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>The Connections window: what it shows, how the main window opens it and keeps it up to date, and when there is a way to it at all.</summary>
public sealed class ConnectionsWindowTests
{
    private static void Press(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public void TheTotalsStandSideBySide() => Sta.Run(() =>
    {
        PjConnections w = ConnectionsScenes.With(ConnectionsScenes.Full);
        Assert.Equal(Visibility.Visible, w.AFigures.Visibility);
        Assert.True(Grid.GetIsSharedSizeScope(w.AFigures), "the two tiles share their row heights, so their figures stand level");
        Assert.Equal("Connections today", w.AToday.Header);
        Assert.Equal("8", w.AToday.Content);
        Assert.Equal("Connections this month", w.ASince.Header);   // counting from the period start, which is the month
        Assert.Equal("44", w.ASince.Content);
        Assert.Equal(Visibility.Collapsed, w.ANothing.Visibility);
        w.Close();
    });

    [Fact]
    public void ItHasTheFamilysTitleBarWithItsNameAndSnaps() => Sta.Run(() =>
    {
        PjConnections w = ConnectionsScenes.With(ConnectionsScenes.Full);
        WindowBar bar = Assert.IsType<WindowBar>(WindowBar.GetBar(w));
        Looks.ShowOutOfSight(w);
        Assert.Contains(Looks.Walk(bar).OfType<TextBlock>(), t => t.Text == "Connections" && t.IsVisible);
        Assert.Equal(["Move window", "Minimise", "Close"], Looks.ControlView(w).Where(p => p.GetAutomationControlType() == AutomationControlType.Button).Select(p => p.GetName()).TakeLast(3));
        Assert.True(WindowSnap.GetSnaps(w));
        w.Close();
    });

    [Fact]
    public void NoAnswerSaysThereAreNoNumbers() => Sta.Run(() =>
    {
        PjConnections w = ConnectionsScenes.With(ConnectionsScenes.Full);
        _ = ConnectionsScenes.Show(w, null);
        Assert.Equal(Visibility.Visible, w.ANothing.Visibility);
        Assert.Equal("No numbers to show just now.", w.ANothing.Text);
        Assert.Equal(Visibility.Collapsed, w.AFigures.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ACountries.Visibility);
        Assert.Equal(Visibility.Collapsed, w.APast.Visibility);
        w.Close();
    });

    [Fact]
    public void TheLinkOpensItWithTheNumbersAndEachLookBringsItUpToDate() => Sta.Run(() =>
    {
        PjMain main = new() { CountsOn = true };
        List<PjConnections> opened = [];
        main.ShowModal = w =>
        {
            PjConnections c = Assert.IsType<PjConnections>(w);
            opened.Add(c);
            Assert.Equal("44", c.ASince.Content);
            Assert.Equal(2, c.APastRows.Children.Count);
            Assert.Equal(Visibility.Visible, c.ACountries.Visibility);
            main.Apply(ConnectionsScenes.Full with { PeriodConnections = 50 }, DateTimeOffset.Now);
            Assert.Equal("53", c.ASince.Content);   // 50 ended and the 3 connected now
            main.Apply(null, DateTimeOffset.Now);
            Assert.Equal(Visibility.Visible, c.ANothing.Visibility);
            c.Close();
            return null;
        };
        Looks.ShowOutOfSight(main);   // an owner has to have been shown
        main.Apply(ConnectionsScenes.Full, DateTimeOffset.Now);
        Press(main.AFigure);
        Assert.Same(main, Assert.Single(opened).Owner ?? main);
        main.Apply(ConnectionsScenes.Full, DateTimeOffset.Now);   // closed: nothing is written to it any more
        Press(main.AFigure);
        Assert.Equal(2, opened.Count);   // and it can be opened again
        main.Close();
    });

    [Fact]
    public void AskedForAgainItComesForwardAndNoSecondIsMade() => Sta.Run(() =>
    {
        PjMain main = new();
        int opened = 0;
        main.ShowModal = w =>
        {
            opened++;
            main.ShowConnectionsFromTray();
            w.Close();
            return null;
        };
        Looks.ShowOutOfSight(main);
        main.Apply(ConnectionsScenes.Full, DateTimeOffset.Now);
        main.ShowConnectionsFromTray();
        Assert.Equal(1, opened);
        main.Close();
    });

    [Fact]
    public void TheFigureThatOpensItIsThereOnlyWhileThereIsSomethingToShow() => Sta.Run(() =>
    {
        PjMain main = new();
        Assert.Equal(Visibility.Collapsed, main.AFigure.Visibility);
        main.Apply(ConnectionsScenes.Full, DateTimeOffset.Now);
        Assert.Equal(Visibility.Visible, main.AFigure.Visibility);
        Assert.Equal(("8 connections today", "Opens Connections."), (System.Windows.Automation.AutomationProperties.GetName(main.AFigure), System.Windows.Automation.AutomationProperties.GetHelpText(main.AFigure)));
        main.Apply(ConnectionsScenes.Full with { ClientsNow = 0, DayConnections = 1 }, DateTimeOffset.Now);
        Assert.Equal("1 connection today", System.Windows.Automation.AutomationProperties.GetName(main.AFigure));
        main.Apply(null, DateTimeOffset.Now);
        Assert.Equal(Visibility.Collapsed, main.AFigure.Visibility);
        main.Close();
    });

    [Fact]
    public void TheKeyboardMovesOnWhenTheFigureGoes() => Sta.Run(() =>
    {
        PjMain main = new();
        Looks.ShowOutOfSight(main);
        main.Apply(ConnectionsScenes.Full, DateTimeOffset.Now);
        Looks.Settle(main);
        Assert.True(main.AFigure.Focus());
        main.Apply(null, DateTimeOffset.Now);
        Assert.False(main.AFigure.IsKeyboardFocused);
        Assert.True(main.ASettings.IsKeyboardFocused || main.AAbout.IsKeyboardFocused, "the keyboard is nowhere");
        main.Close();
    });
}
