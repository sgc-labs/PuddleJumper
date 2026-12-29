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
        Assert.Equal("Today", w.AToday.Header);
        Assert.Equal("8", w.AToday.Content);
        Assert.Equal("This month", w.ASince.Header);   // counting from the period start, which is the month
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
        Assert.Contains(Looks.Walk(bar).OfType<TextBlock>(), t => t.Text == "Puddle Jumper connections" && t.IsVisible);
        Assert.Equal(["Move window", "Minimise", "Close"], Looks.ControlView(w).Where(p => p.GetAutomationControlType() == AutomationControlType.Button).Select(p => p.GetName()).TakeLast(3));
        Assert.True(WindowSnap.GetSnaps(w));
        w.Close();
    });

    /// <summary>Close is the one main button, as in About, and what the page holds is in its middle whether or not it scrolls.</summary>
    [Fact]
    public void CloseIsTheMainButtonAndThePageIsInTheMiddle() => Sta.Run(() =>
    {
        PjConnections w = ConnectionsScenes.With(ConnectionsScenes.Full);
        Looks.ShowOutOfSight(w);
        Assert.Equal(["Close"], WindowRules.MainButtons(w));
        foreach (double height in (ReadOnlySpan<double>)[2000, 400])
        {
            w.MaxHeight = height;
            Looks.Settle(w);
            Assert.Equal(height < 1000, w.AScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible);
            Rect held = w.AFigures.TransformToAncestor(w.AScroll).TransformBounds(new Rect(w.AFigures.RenderSize));
            Assert.Equal((28, 28), (held.Left, w.AScroll.ActualWidth - held.Right));
        }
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
        Assert.Equal(Visibility.Collapsed, w.ADays.Visibility);
        w.Close();
    });

    /// <summary>The sharing program counts from zero there: "0 connections today" would be said beside "The data count was lost".</summary>
    [Fact]
    public void ALostCountShowsNoZeros() => Sta.Run(() =>
    {
        SnowflakeReading lost = new() { State = ProxyState.PausedForLostTotals, ClientsNow = 0, PeriodStart = DateTimeOffset.Now };
        ProxyView view = new ProxyStatus { HasShared = () => true }.Show(lost, DateTimeOffset.Now);
        Assert.True(view.Summary.IsCountLost);
        ConnectionNumbers numbers = ConnectionNumbers.Of(view, countsOn: true);
        Assert.Null(numbers.Figures);
        Assert.Null(numbers.Days);
        Assert.False(numbers.Any);
        PjMain main = new(new ProxyStatus { HasShared = () => true });
        main.ApplyView(view);
        Assert.Equal((SnowflakeSummary.TotalsWereLost.Headline, string.Empty), (main.AHero.Headline, main.ABar.Figure));
        main.Close();
    });

    /// <summary>The pictures' own numbers: this month's days make the month, and the days before it fit in the last one.</summary>
    [Fact]
    public void TheSampleAddsUp()
    {
        SnowflakeReading full = ConnectionsScenes.Full;
        ILookup<bool, PastDay> days = full.PastDays.ToLookup(day => day.Day > ConnectionsScenes.November.To);
        Assert.Equal(full.PeriodConnections, full.DayConnections + days[true].Sum(day => day.Connections));
        Assert.Equal(full.PeriodKB, full.DayKB + days[true].Sum(day => day.KB));
        Assert.InRange(days[false].Sum(day => day.Connections), 1, ConnectionsScenes.November.Connections);
        Assert.InRange(days[false].Sum(day => day.KB), 1, ConnectionsScenes.November.KB);
        Assert.InRange(full.Countries.Sum(country => country.Connections), 1, full.PeriodConnections);
    }

    /// <summary>The chart ends with today, which counts who is connected now, as today's figure does.</summary>
    [Fact]
    public void TheDaysEndWithTodayAsItsFigureSaysIt() => Sta.Run(() =>
    {
        DateTime today = ConnectionsScenes.Taken.Date;
        PjConnections w = ConnectionsScenes.With(ConnectionsScenes.Full);
        Assert.Equal(Visibility.Visible, w.ADays.Visibility);
        Assert.Equal(30, w.ADays.Days.Count);
        Assert.Equal(new DayCount(today, 8, 1_200_000_000), w.ADays.Days[^1]);
        Assert.Equal(new DayCount(today.AddDays(-1), 1, 60_000_000), w.ADays.Days[^2]);
        Assert.False(w.ADays.Days[^4].Counted);   // a day the sharing program has nothing of
        w.Close();
    });

    /// <summary>With nothing counted yet it says so once; beside finished months it does not, and an account that sees only the hourly numbers gets no days and no word about them.</summary>
    [Fact]
    public void DaysAreThereOnlyWhereThereIsSomethingToSayOfThem() => Sta.Run(() =>
    {
        SnowflakeReading none = ConnectionsScenes.Full with { ClientsNow = 0, DayConnections = 0, DayKB = 0, PeriodConnections = 0, PeriodKB = 0, PastDays = [] };
        PjConnections w = ConnectionsScenes.With(none with { PastMonths = [] });
        Assert.Equal((Visibility.Visible, 0), (w.ADays.Visibility, w.ADays.Days.Count));
        Assert.Equal("Open and finished connections. Data sent and received.", System.Windows.Automation.AutomationProperties.GetHelpText(w.AToday));
        _ = ConnectionsScenes.Show(w, none);
        Assert.Equal(Visibility.Collapsed, w.ADays.Visibility);
        _ = ConnectionsScenes.Show(w, none with { PastMonths = [], PeriodConnections = 41 });   // the day of the update: this month's count is older than the days
        Assert.Equal(Visibility.Collapsed, w.ADays.Visibility);

        ProxyStatus other = new() { AccountCanApprove = false };
        other.NoteDetails(new ServiceDetails(Closed: true, Numbers: new SharedNumbers(DateTimeOffset.UtcNow, 8, 350, new DateOnly(2026, 12, 1), 44, 4600)));
        other.NoteStopped(false);
        w.Apply(ConnectionNumbers.Of(other.Show(null, DateTimeOffset.Now), countsOn: true));
        Assert.Equal(("8", "44", Visibility.Collapsed, "Updated every hour"), (w.AToday.Content, w.ASince.Content, w.ADays.Visibility, w.AChecked.Text));
        Assert.Equal("Finished connections. Data sent and received.", System.Windows.Automation.AutomationProperties.GetHelpText(w.ASince));

        other.NoteDetails(new ServiceDetails(Closed: true));
        w.Apply(ConnectionNumbers.Of(other.Show(null, DateTimeOffset.Now), countsOn: true));
        Assert.Equal((Visibility.Visible, "Numbers are not shown on this Windows account.", string.Empty), (w.ANothing.Visibility, w.ANothing.Text, w.AChecked.Text));

        other.NoteStopped(true);   // nobody on this PC sees numbers of sharing that is stopped
        w.Apply(ConnectionNumbers.Of(other.Show(null, DateTimeOffset.Now), countsOn: true));
        Assert.Equal("No numbers to show just now.", w.ANothing.Text);
        w.Close();
    });

    /// <summary>With the app in the tray since sign-in the main window has not looked at anything yet; the tray has.</summary>
    [Fact]
    public void FromTheTrayItOpensWithTheTraysNumbers() => Sta.Run(() =>
    {
        ProxyStatus status = new() { HasShared = () => true };
        PjMain main = new(status);
        string? today = null;
        using IDisposable shows = SecondWindow.UseShow(w =>
        {
            today = (string)((PjConnections)w).AToday.Content;
            w.Close();
            return null;
        });
        _ = status.Observe(ConnectionsScenes.Full, DateTimeOffset.Now);
        Looks.ShowOutOfSight(main);
        main.ShowConnectionsFromTray();
        Assert.Equal("8", today);
        main.Close();
    });

    /// <summary>It is as tall as what it holds, up to what fits the smallest screen the family is made for; then the page scrolls and Close stays in view.</summary>
    [Fact]
    public void ItGrowsWithWhatItHoldsUpToItsMost() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(100);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-20000, -20000, 1920, 1032));
        double Tall(SnowflakeReading? reading, bool scrolls)
        {
            PjConnections w = ConnectionsScenes.With(reading);
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Assert.Equal(420, w.ActualWidth, 0.5);
            Assert.Equal(scrolls, w.AScroll.ScrollableHeight > 1);
            Assert.True(w.AClose.IsVisible);
            double tall = w.ActualHeight;
            w.Close();
            return tall;
        }
        double nothing = Tall(null, scrolls: false), figures = Tall(ConnectionsScenes.Full with { PastDays = [], PastMonths = [ConnectionsScenes.November], DayConnections = 0, DayKB = 0, ClientsNow = 0 }, scrolls: false);
        Assert.True(nothing < figures && figures < 662, $"{nothing}, {figures}");
        Assert.Equal(662, Tall(ConnectionsScenes.Full, scrolls: true), 0.5);
    });

    [Fact]
    public void TheLinkOpensItWithTheNumbersAndEachLookBringsItUpToDate() => Sta.Run(() =>
    {
        PjMain main = new() { CountsOn = true };
        List<PjConnections> opened = [];
        using IDisposable shows = SecondWindow.UseShow(w =>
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
        });
        Looks.ShowOutOfSight(main);   // an owner has to have been shown
        main.Apply(ConnectionsScenes.Full, DateTimeOffset.Now);
        Press(main.AFigure);
        Assert.Same(main, Assert.Single(opened).Owner);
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
        using IDisposable shows = SecondWindow.UseShow(w =>
        {
            opened++;
            main.ShowConnectionsFromTray();
            w.Close();
            return null;
        });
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
