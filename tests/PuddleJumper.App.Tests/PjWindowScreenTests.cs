// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper's real windows on a screen of a known size: a window that grows after it is placed stays inside the usable area with its
/// Close button in view, and the main window shows a scroll bar only when there is something to scroll to. The screen is a made-up area far from any real
/// one, so the tests give the same answer on every PC, and a small one is tried as well as a big one.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class PjWindowScreenTests
{
    private static Rect Screen(double width, double height) => new(-10000, -10000, width, height);

    private static void AssertOnScreen(Window w, Rect area, Button button, string when)
    {
        Rect seen = SeenFrame.Of(w);
        Assert.True(seen.Top >= area.Top - 0.5, $"{when}: top {seen.Top} is above {area.Top}");
        Assert.True(seen.Bottom <= area.Bottom + 0.5, $"{when}: bottom {seen.Bottom} is below {area.Bottom}");
        Assert.True(seen.Left >= area.Left - 0.5 && seen.Right <= area.Right + 0.5, $"{when}: the window is off the side of the screen");
        Rect where = button.TransformToAncestor(w).TransformBounds(new Rect(button.RenderSize));
        Assert.True(button.IsVisible && where.Bottom <= w.RenderSize.Height + 0.5 && where.Top >= 0, $"{when}: {button.Content} is cut off");
    }

    [Theory]
    [InlineData(1920, 1032, 225)]   // what a virtual machine showed: About, 225% text, the small print open, placed 82 units from the top
    [InlineData(1920, 1032, 100)]
    [InlineData(1024, 700, 225)]    // and a small screen
    [InlineData(1024, 700, 100)]
    [InlineData(1366, 728, 150)]
    public void AboutKeepsCloseOnScreenWhenSmallPrintOpens(double width, double height, int percent) => Sta.Run(() =>
    {
        Rect area = Screen(width, height);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        using IDisposable text = TextScale.Force(percent);
        PjAbout w = new(_ => null, System.IO.Path.GetTempPath(), () => true) { WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left + 200, Top = area.Top + 82, ShowActivated = false };
        w.Show();
        w.UpdateLayout();
        AssertOnScreen(w, area, w.AClose, "closed");
        double top = w.Top;
        double closedHeight = w.ActualHeight;

        w.ASmallPrint.IsExpanded = true;   // the person opens the small print: the window grows
        Assert.True(Sta.Until(() => w.ActualHeight > closedHeight + 20 || w.ActualHeight >= area.Height - 1), $"the window did not grow ({closedHeight} to {w.ActualHeight})");
        w.UpdateLayout();
        Assert.True(w.ActualHeight <= area.Height + 0.5, $"the window is {w.ActualHeight} tall on a screen {area.Height} tall");
        AssertOnScreen(w, area, w.AClose, "opened");
        if (top + (SeenFrame.Of(w).Bottom - w.Top) > area.Bottom + 0.5) { Assert.True(w.Top < top, "it grew past the bottom, so it was moved up"); }   // the case the virtual machine showed

        w.ASmallPrint.IsExpanded = false;   // and closes it again
        Assert.True(Sta.Until(() => w.ActualHeight < closedHeight + 20));
        AssertOnScreen(w, area, w.AClose, "closed again");
        w.Close();
    });

    [Fact]
    public void AboutPutLowBeforeItIsShownOpensThere() => Sta.Run(() =>
    {
        // the row for an error is empty until there is one: when its Visibility came from a binding it took room until that was looked up, so the window was too tall
        // for the place it was given, and was moved up (sgc-labs/sgc-shared#272)
        Rect area = Screen(1366, 3000);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        PjAbout About(double top) => new(_ => null, System.IO.Path.GetTempPath(), () => true) { WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left + 100, Top = area.Top + top, ShowActivated = false };
        PjAbout first = About(0);
        first.Show();
        first.UpdateLayout();
        double height = first.ActualHeight;
        first.Close();

        area = Screen(1366, height + 40);
        PjAbout low = About(30);   // 10 to spare below it
        low.Show();
        low.UpdateLayout();
        Assert.Equal(height, low.ActualHeight, 0.5);
        Assert.Equal(area.Top + 30, low.Top, 0.5);
        low.Close();
    });

    [Fact]
    public void AboutAt225OnASmallScreenGrowsPastItAndIsMovedUp() => Sta.Run(() =>
    {
        Rect area = Screen(1920, 900);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        using IDisposable text = TextScale.Force(225);
        PjAbout w = new(_ => null, System.IO.Path.GetTempPath(), () => true) { WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left + 200, Top = area.Top + 82, ShowActivated = false };
        w.Show();
        w.UpdateLayout();
        double top = w.Top;
        w.ASmallPrint.IsExpanded = true;
        Assert.True(Sta.Until(() => w.Top < top - 1 || w.ActualHeight >= area.Height - 1), "the window was not moved up as it grew");
        w.UpdateLayout();
        Assert.True(w.ActualHeight > area.Height - top + area.Top - 1, "the test is only worth something if the opened window is taller than the room below it");
        AssertOnScreen(w, area, w.AClose, "opened");
        w.Close();
    });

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
    [InlineData(1024, 600, 225, true)]     // a small screen holds the window to 92% of its height: about 250 units are out of view
    [InlineData(1024, 400, 100, true)]     // and so does a very small one, at the normal text size
    public void ScrollBarAndTabStopOnlyWhenContentIsHidden(int width, int height, int percent, bool outOfView) => Sta.Run(() =>
    {
        Rect area = Screen(width, height);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        using IDisposable text = TextScale.Force(percent);
        PjMain w = ShownMain(area);
        ScrollViewer scroll = w.AScroll;
        double hidden = scroll.ExtentHeight - scroll.ViewportHeight;   // worked out from what is drawn, not from the property the rule reads
        Assert.True(w.ActualHeight <= area.Height + 0.5, $"{w.ActualHeight} tall on a screen {area.Height} tall");
        if (outOfView) { Assert.True(hidden > 100, $"{hidden} units out of view: the test is only worth something if a lot is"); }
        else { Assert.True(hidden <= ScrollAccess.ScrollTolerance, $"{hidden} units are out of view, so a bar would be for something"); }
        Assert.Equal(outOfView, scroll.IsTabStop);
        Assert.Equal(outOfView, scroll.Focusable);
        Assert.Equal(outOfView ? Visibility.Visible : Visibility.Collapsed, scroll.ComputedVerticalScrollBarVisibility);
        w.Close();
    });
}
