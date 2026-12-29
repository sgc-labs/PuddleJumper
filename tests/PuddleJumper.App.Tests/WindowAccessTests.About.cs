// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class WindowAccessTests
{
    /// <summary>About with a What's new in it, whatever the running version added.</summary>
    private static PjAbout About(Action<ProcessStartInfo>? started = null)
    {
        PjAbout w = new(info => { started?.Invoke(info); return null; }, Path.GetTempPath(), () => true);
        w.ShowChanges(WhatsNewTests.SampleEntry);
        return w;
    }

    // ---- tab order ----

    [Fact]
    public void TabVisitsTheAboutWindowTopToBottomAndEndsOnClose() => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1920, 4000));   // a screen with room for all of About, whatever screen this PC has
        PjAbout w = AboutOn(4000);
        Assert.Same(w.AClose, Looks.Focused(w));   // it starts on Close: Enter or Esc leaves
        // Tab goes round from Close down the page, and the two buttons for getting help come last, before Close again. All of About is in view, so the scrolling
        // area is not a stop (it is one exactly when there is something to scroll to: OnAScreenTooSmallForAbout... below, and the pixel test after it)
        Assert.False(ScrollAccess.NeedsScrolling(w.AScroll.ScrollableHeight), $"{w.AScroll.ScrollableHeight} out of view on a screen 4000 tall");
        Assert.False(w.AScroll.IsTabStop);
        Assert.False(w.AScroll.Focusable);
        Assert.Equal(["Check for a newer version", "Is it safe for me", "What's new", "Licence", "Source code", "Other software", "Save a log file", "Report a problem"], TabOrder(w).Where(n => n != "Move window"));
        Assert.Equal("Move window", TabOrder(w)[0]);   // the title bar's own button, after the last of the window's
        Assert.Same(w.AClose, Looks.Focused(w));   // and it ends back on Close
        w.Close();
    });

    [Fact]
    public void OnASmallScreenAboutScrollsAndCloseStaysInView() => Sta.Run(() =>
    {
        PjAbout w = About();
        w.MaxHeight = 300;   // the work area of a small screen at high scaling: About is taller than that, so it scrolls
        Looks.ShowOutOfSight(w);
        Assert.True(ScrollAccess.NeedsScrolling(w.AScroll.ScrollableHeight), $"{w.AScroll.ScrollableHeight} out of view: the test is only worth something if About scrolls");
        Assert.True(w.AScroll.IsTabStop && w.AScroll.Focusable);
        string[] order = [.. TabOrder(w).Where(n => n != "Move window")];
        Assert.Equal("About Puddle Jumper, scrolling text", order[0]);
        Assert.Equal("Report a problem", order[^1]);
        Assert.Equal(9, order.Length);
        Assert.Same(w.AClose, Looks.Focused(w));
        Assert.True(w.AClose.TransformToAncestor(w).TransformBounds(new Rect(w.AClose.RenderSize)).Bottom <= w.RenderSize.Height + 0.5);   // Close is in the window, below the scrolling area
        w.Close();
    });

    /// <summary>About shown on a test screen (<see cref="ScrollAccess.UseWorkArea"/>) of the given height, held to it as the app holds it.</summary>
    private static PjAbout AboutOn(double screenHeight)
    {
        PjAbout w = About();
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        (w.Left, w.Top, w.ShowActivated, w.ShowInTaskbar) = (-10000, -10000, false, false);
        w.Show();
        Looks.Settle(w);
        Assert.True(w.ActualHeight <= screenHeight + 0.5, $"{w.ActualHeight} tall on a screen {screenHeight} tall");
        return w;
    }

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void AboutOnlyScrollsWhenMoreThanAPixelIsHidden(int percent) => Sta.Run(() =>
    {
        // Layout rounds to whole pixels, so About held to a screen just short of it hides a pixel of its foot: not something to scroll to, so Tab
        // must not stop on an area that does not move and no bar is drawn for it. The tab-order test above runs on whatever screen the machine
        // has; this one makes the case happen.
        using IDisposable text = TextScale.Force(percent);
        double height = 4000;
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1920, height));
        PjAbout tall = AboutOn(height);
        double natural = tall.ActualHeight;
        double pixel = 1 / System.Windows.Media.VisualTreeHelper.GetDpi(tall).DpiScaleY;   // one pixel of the screen, in the window's units: layout rounds to these
        Assert.True(tall.AScroll.ScrollableHeight < 0.01, $"{tall.AScroll.ScrollableHeight} out of view on a screen {height} tall");
        tall.Close();

        height = natural - pixel;   // a screen one pixel too short for About
        PjAbout w = AboutOn(height);
        ScrollViewer scroll = w.AScroll;
        double hidden = scroll.ExtentHeight - scroll.ViewportHeight;   // worked out from what is laid out, not from the property the rule reads
        Assert.True(hidden > pixel / 2 && hidden <= ScrollAccess.ScrollTolerance + ScrollAccess.ScrollEpsilon,
            $"{hidden} units out of view: the test is only worth something if a pixel is. Natural height {natural}, a pixel {pixel}, window {w.ActualWidth} by {w.ActualHeight}, "
            + $"viewport {scroll.ViewportWidth} by {scroll.ViewportHeight}, content {scroll.ExtentHeight} tall, scroll bar {scroll.ComputedVerticalScrollBarVisibility}");
        Assert.False(scroll.IsTabStop);
        Assert.False(scroll.Focusable);
        Assert.Equal(Visibility.Collapsed, scroll.ComputedVerticalScrollBarVisibility);
        Assert.Equal("Check for a newer version", TabOrder(w).First(n => n != "Move window"));   // Tab goes from Close and the title bar straight to the page, whose first button is under the version
        w.Close();

        height = natural - 6;   // a few units too short: a line's foot is out of view, and the keyboard must reach it
        w = AboutOn(height);
        scroll = w.AScroll;
        hidden = scroll.ExtentHeight - scroll.ViewportHeight;
        Assert.True(hidden > 3, $"{hidden} units out of view");
        Assert.True(scroll.IsTabStop && scroll.Focusable);
        Assert.Equal(Visibility.Visible, scroll.ComputedVerticalScrollBarVisibility);
        Assert.Equal("About Puddle Jumper, scrolling text", TabOrder(w).First(n => n != "Move window"));
        w.Close();
    });

    // ---- where the keyboard starts, Enter and Esc ----

    [Fact]
    public void EnterAndEscBothCloseTheAboutWindow() => Sta.Run(() =>
    {
        PjAbout w = About();
        Assert.True(w.AClose.IsDefault && w.AClose.IsCancel);            // the wiring, whether or not Windows lets a test type
        Looks.ShowOutOfSight(w);
        PresentationSource source = PresentationSource.FromVisual(w)!;
        Assert.True(AccessKeyManager.IsKeyRegistered(source, Looks.Enter.ToString()));
        Assert.True(AccessKeyManager.IsKeyRegistered(source, Looks.Esc.ToString()));
        w.Close();
        Assert.True(Looks.DialogEndedByKey(About(), Looks.Esc));    // typed as the keyboard does: it ends
        Assert.True(Looks.DialogEndedByKey(About(), Looks.Enter));  // Close has the keyboard, so Enter presses it
    });

    [Fact]
    public void EnterClosesAboutAlsoWhileTheUpdateIsTheBlueButton() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Found);
        PjAbout Found() => new(_ => null, Path.GetTempPath(), () => true, new ReleaseNews(update.Update));
        PjAbout w = Found();
        Assert.True(w.AClose.IsDefault && w.AClose.IsCancel);
        Assert.False(w.AGetNew.IsDefault);
        Looks.ShowOutOfSight(w);
        Assert.Same(w.AClose, Looks.Focused(w));   // never on the update: a key pressed as the window opens starts nothing
        w.Close();
        Assert.True(Looks.DialogEndedByKey(Found(), Looks.Enter));
        Assert.Equal(0, update.Downloads);
    });

    [Fact]
    public void AnErrorInAboutIsAnnouncedAndCanBeSelectedAndCopied() => Sta.Run(() =>
    {
        PjAbout w = new(_ => throw new System.ComponentModel.Win32Exception("no"), Path.GetTempPath(), () => true);
        Looks.ShowOutOfSight(w);
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        w.OnSource(w, new RoutedEventArgs());
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        Assert.Same(w.AProblem, Assert.Single(said));
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(w.AProblem));
        Assert.Equal(w.AProblem.Text, Peer(w.AProblem).GetName());
        AssertIsALineOfTextNotAField(w.AProblem);
        Assert.True(w.AProblem.IsReadOnly);
        Assert.True(w.AProblem.Focusable && w.AProblem.IsTabStop);   // the keyboard can reach it to select
        w.AProblem.SelectAll();
        Assert.Equal(w.AProblem.Text, w.AProblem.SelectedText);
        Assert.Contains(PjAbout.SourceOnline, w.AProblem.SelectedText, StringComparison.Ordinal);   // the address, to copy
        w.OnSource(w, new RoutedEventArgs());
        Assert.Equal(2, said.Count);                                   // again, if it happens again
        w.Close();
    });
}
