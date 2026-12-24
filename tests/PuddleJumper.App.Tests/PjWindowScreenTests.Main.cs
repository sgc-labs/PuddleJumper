// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class PjWindowScreenTests
{
    // ---- the main window's scroll bar ----

    private static PjMain ShownMain(Rect area)
    {
        PjMain w = new() { Probe = _ => Task.FromResult(PuddleJumper.Core.ControlResult.Done), WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left, Top = area.Top, ShowActivated = false, ShowInTaskbar = false };
        w.Apply(new PuddleJumper.Core.SnowflakeReading { State = PuddleJumper.Core.ProxyState.Running, ClientsNow = 3, NatType = "unrestricted", BrokerOk = true, BridgeOk = true, Version = "0.9.0" }, DateTimeOffset.Now);
        w.Show();
        w.UpdateLayout();
        return w;
    }

    [Theory]
    [InlineData(1920, 1032, 100)]
    [InlineData(1024, 600, 225)]   // a small screen at the largest text: the button a stuck person needs is still in view
    [InlineData(1024, 400, 100)]
    public void StartButtonIsOnScreenWithAllItsWordsWhenNotReady(int width, int height, int percent) => Sta.Run(() =>
    {
        Rect area = Screen(width, height);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        using IDisposable text = TextScale.Force(percent);
        PjMain w = new() { Read = _ => Task.FromResult<PuddleJumper.Core.SnowflakeReading?>(null), Probe = _ => Task.FromResult(PuddleJumper.Core.ControlResult.Done), WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left, Top = area.Top, ShowActivated = false, ShowInTaskbar = false };
        PuddleJumper.Core.ProxyStatus status = new();
        DateTimeOffset t = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        _ = status.Observe(null, t, forWindow: true);
        w.ApplyView(status.Observe(null, t + PuddleJumper.Core.ProxyStatus.WindowPatience, forWindow: true)!);
        w.Show();
        w.UpdateLayout();
        Assert.Equal("Sharing is not ready yet", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        AssertOnScreen(w, area, w.AAction, $"{width}x{height} at {percent}%");
        w.Close();
    });

    [Theory]
    [InlineData(1920, 1032, 100, false)]   // everything of the Good state fits, with room to spare
    [InlineData(1920, 1032, 225, false)]   // the window grows with the text and still holds all of it
    [InlineData(1024, 600, 225, true)]     // with Learn more open, a small screen at the largest text
    [InlineData(1024, 300, 100, true)]     // and a very small one, at the normal text size
    public void ScrollBarAndTabStopOnlyWhenContentIsHidden(int width, int height, int percent, bool outOfView) => Sta.Run(() =>
    {
        Rect area = Screen(width, height);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        using IDisposable text = TextScale.Force(percent);
        PjMain w = ShownMain(area);
        w.AHero.IsOpen = outOfView;
        w.UpdateLayout();
        ScrollViewer scroll = w.AScroll;
        double hidden = scroll.ExtentHeight - scroll.ViewportHeight;   // worked out from what is drawn, not from the property the rule reads
        Assert.True(w.ActualHeight <= area.Height + 0.5, $"{w.ActualHeight} tall on a screen {area.Height} tall");
        if (outOfView) { Assert.True(hidden > 20, $"{hidden} units out of view: the test is only worth something if a lot is"); }
        else { Assert.True(hidden <= ScrollAccess.ScrollTolerance, $"{hidden} units are out of view, so a bar would be for something"); }
        Assert.Equal(outOfView, scroll.IsTabStop);
        Assert.Equal(outOfView, scroll.Focusable);
        Assert.Equal(outOfView ? Visibility.Visible : Visibility.Collapsed, scroll.ComputedVerticalScrollBarVisibility);
        w.Close();
    });
}
