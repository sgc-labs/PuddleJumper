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
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>Past months in Puddle Jumper's main window (issue #22): there only when a month is over, a line to a month, and copied as text.</summary>
public sealed class MainWindowPastMonthsTests
{
    private static readonly PastMonth November = new(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 350, 12);
    private static readonly PastMonth October = new(new DateOnly(2026, 10, 15), new DateOnly(2026, 10, 31), 4600, 1);

    private static SnowflakeReading Reading(params PastMonth[] months) => new()
    {
        State = ProxyState.Running,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
        PastMonths = months,
    };

    private static string[] Rows(PjMain w) => [.. w.APastRows.Children.Cast<Panel>().Select(row => string.Join(": ", row.Children.OfType<TextBlock>().Select(t => t.Text)))];

    private static void Copy(PjMain w) => w.APastCopy.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public void WithNoMonthOverThereIsNothing() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Reading(), DateTimeOffset.Now);
        Assert.Equal(Visibility.Collapsed, w.APast.Visibility);
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal(Visibility.Collapsed, w.APast.Visibility);
        w.Close();
    });

    [Fact]
    public void EachMonthIsALineNewestFirstAndItIsClosedUntilOpened() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Reading(November, October), DateTimeOffset.Now);
        Assert.Equal(Visibility.Visible, w.APast.Visibility);
        Assert.False(w.APast.IsExpanded);
        Assert.Equal([November.Line, October.Line], Rows(w));
        w.Apply(null, DateTimeOffset.Now);   // the proxy did not answer: nothing stale stays on screen
        Assert.Equal(Visibility.Collapsed, w.APast.Visibility);
        Assert.Empty(w.APastRows.Children);
        w.Close();
    });

    [Fact]
    public void TheSameMonthsAgainLeaveTheRowsAndWhatWasSaidAlone() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Reading(November), DateTimeOffset.Now);
        w.APast.IsExpanded = true;
        UIElement row = w.APastRows.Children[0];
        Copy(w);
        w.Apply(Reading(November with { }), DateTimeOffset.Now);   // the next look at the proxy: equal, not the same object
        Assert.Same(row, w.APastRows.Children[0]);
        Assert.True(w.APast.IsExpanded);
        Assert.Equal(PjMain.PastCopied, w.APastState.Text);
        w.Apply(Reading(November, October), DateTimeOffset.Now);
        Assert.Equal(2, w.APastRows.Children.Count);
        Assert.Equal(Visibility.Collapsed, w.APastState.Visibility);   // what was copied is not what is on show any more
        w.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CopyPutsTheLinesOnTheClipboardAndSaysWhetherItWorked(bool works) => Sta.Run(() =>
    {
        List<string> copied = [];
        PjMain w = new() { CopyToClipboard = text => { copied.Add(text); return works; } };
        w.Apply(Reading(November, October), DateTimeOffset.Now);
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
        Assert.Equal(works ? PjMain.PastCopied : PjMain.PastNotCopied, w.APastState.Text);
        Assert.Equal(Visibility.Visible, w.APastState.Visibility);
        Assert.Equal(2, said.Count(e => ReferenceEquals(e, w.APastState)));   // said again when it is pressed again
        Assert.Equal(2, shown);   // and scrolled to: it is under the button, at the foot of the window
        w.Close();
    });
}
