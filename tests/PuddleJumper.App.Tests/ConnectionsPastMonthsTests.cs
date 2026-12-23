// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.TestSupport;
using PjConnections = PuddleJumper.App.ConnectionsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>Past months in the Connections window: there only when a month is over, a line to a month, and copied as text.</summary>
public sealed class ConnectionsPastMonthsTests
{
    private static readonly PastMonth November = ConnectionsScenes.November;
    private static readonly PastMonth October = ConnectionsScenes.October;

    private static SnowflakeReading Reading(params PastMonth[] months) => new()
    {
        State = ProxyState.Running,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
        PastMonths = months,
    };

    private static string[] Rows(PjConnections w) => [.. w.APastRows.Children.Cast<Panel>().Select(row => string.Join(": ", row.Children.OfType<TextBlock>().Select(t => t.Text)))];

    private static void Copy(PjConnections w) => w.APastCopy.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public void WithNoMonthOverThereIsNothing() => Sta.Run(() =>
    {
        PjConnections w = new();
        _ = ConnectionsScenes.Show(w, Reading());
        Assert.Equal(Visibility.Collapsed, w.APast.Visibility);
        _ = ConnectionsScenes.Show(w, null);
        Assert.Equal(Visibility.Collapsed, w.APast.Visibility);
        w.Close();
    });

    [Fact]
    public void MonthsNewestFirstClosedAndClearedWithNoReading() => Sta.Run(() =>
    {
        PjConnections w = new();
        _ = ConnectionsScenes.Show(w, Reading(November, October));
        Assert.Equal(Visibility.Visible, w.APast.Visibility);
        Assert.False(w.APast.IsExpanded);
        Assert.Equal([November.Line, October.Line], Rows(w));
        _ = ConnectionsScenes.Show(w, null);   // the proxy did not answer: nothing stale stays on screen
        Assert.Equal(Visibility.Collapsed, w.APast.Visibility);
        Assert.Empty(w.APastRows.Children);
        w.Close();
    });

    [Fact]
    public void TheSameMonthsAgainLeaveTheRowsAndWhatWasSaidAlone() => Sta.Run(() =>
    {
        PjConnections w = new();
        _ = ConnectionsScenes.Show(w, Reading(November));
        w.APast.IsExpanded = true;
        UIElement row = w.APastRows.Children[0];
        Copy(w);
        _ = ConnectionsScenes.Show(w, Reading(November with { }));   // the next look at the proxy: equal, not the same object
        Assert.Same(row, w.APastRows.Children[0]);
        Assert.True(w.APast.IsExpanded);
        Assert.Equal(PjConnections.PastCopied, w.APastState.Text);
        _ = ConnectionsScenes.Show(w, Reading(November, October));
        Assert.Equal(2, w.APastRows.Children.Count);
        Assert.Equal(Visibility.Collapsed, w.APastState.Visibility);   // what was copied is not what is on show any more
        w.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CopyPutsMonthsOnClipboardAndShowsAndSaysIfItWorked(bool works) => Sta.Run(() =>
    {
        List<string> copied = [];
        PjConnections w = new() { CopyToClipboard = text => { copied.Add(text); return works; } };
        _ = ConnectionsScenes.Show(w, Reading(November, October));
        w.APast.IsExpanded = true;
        List<UIElement> said = [];
        int shown = 0;
        w.APastState.AddHandler(FrameworkElement.RequestBringIntoViewEvent, (RequestBringIntoViewEventHandler)((_, _) => shown++), handledEventsToo: true);
        using (LiveRegion.Watch(said))
        {
            Copy(w);
            Copy(w);
        }
        Assert.Equal([PastMonths.CopyText([November, October]), PastMonths.CopyText([November, October])], copied);
        Assert.Equal(works ? PjConnections.PastCopied : PjConnections.PastNotCopied, w.APastState.Text);
        Assert.Equal(Visibility.Visible, w.APastState.Visibility);
        Assert.Equal(2, said.Count(e => ReferenceEquals(e, w.APastState)));   // said again when it is pressed again
        Assert.Equal(2, shown);   // and scrolled to: it is under the button, at the foot of the window
        w.Close();
    });
}
