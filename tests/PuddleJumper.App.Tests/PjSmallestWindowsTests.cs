// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Xunit.Abstractions;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// PuddleJumper#245: the setup notice and Settings as small as a person can make them (their MinHeight, which grows with the text size) still hold a body worth reading between a
/// header and footer that stay put, and nothing is cut at any text size from 100% to 225%. At 225% the minimum used to leave the setup notice's body about a line and a half and Settings,
/// with its error showing, a sliver of its choices. Both windows keep their body in a scroll area with the family's bar and its track; the buttons are whole below it. The body of
/// the notice is at least its question and three lines of text, and Settings' choices at least four, in every state tried (the account open, an error showing, an update showing),
/// in light, dark and high contrast.
/// </summary>
[Collection("TextScale")]   // the text size is process-wide: never beside a test that draws a window at 100%
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class PjSmallestWindowsTests(ITestOutputHelper output)
{
    private static readonly int[] Percents = [100, 125, 150, 175, 200, 225];

    private static readonly bool[] Opens = [false, true];
    private static readonly (bool, bool)[] Cases = [(false, false), (true, false), (true, true)];

    public static TheoryData<int> Sizes()
    {
        TheoryData<int> data = [];
        foreach (int percent in Percents) { data.Add(percent); }
        return data;
    }

    private static FrameworkElement Frame(Window w) => (FrameworkElement)w.Content;

    private static Rect Box(FrameworkElement e, Window w) => e.TransformToAncestor(Frame(w)).TransformBounds(new Rect(e.RenderSize));

    /// <summary>The height of one line of body text at the text size in force.</summary>
    private static double BodyLine(Window w)
    {
        TextBlock probe = new() { Text = "Ag", Style = (Style)w.FindResource("Brand.Style.Text.Body") };
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize.Height;
    }

    /// <summary>Puts a shown window at exactly its minimum height, on a screen far bigger than it, so the minimum is the window's own and not the screen's.</summary>
    private static void AtItsSmallest(Window w)
    {
        w.MaxHeight = double.PositiveInfinity;
        Looks.ShowOutOfSight(w);
        w.SizeToContent = SizeToContent.Manual;
        w.Width = w.MinWidth;
        w.Height = w.MinHeight;
        w.UpdateLayout();
        Looks.Settle(w);
    }

    /// <summary>The body scrolls inside a header and footer that stay put: its bar, with its track, is shown whenever there is more, and the buttons are whole below it.</summary>
    private void CheckBody(Window w, ScrollViewer body, FrameworkElement[] footer, double wanted, string where)
    {
        Size client = Frame(w).RenderSize;
        Rect view = Box(body, w);
        output.WriteLine($"{where}: window {w.ActualWidth:0}x{w.ActualHeight:0} (minimum {w.MinWidth:0}x{w.MinHeight:0}), body {view.Height:0} tall of {body.ExtentHeight:0}, wanted {wanted:0}");
        Assert.True(w.ActualHeight <= w.MinHeight + 0.5, $"{where}: the window is not at its minimum ({w.ActualHeight})");
        Assert.True(view.Height >= wanted, $"{where}: the body shows {view.Height:0} of the window, less than the {wanted:0} it should ({view})");
        foreach (FrameworkElement part in footer)
        {
            Assert.True(part.IsVisible, $"{where}: {part.Name} is not shown");
            Rect box = Box(part, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5 && box.Top >= view.Bottom - 0.5 && box.Bottom <= client.Height + 0.5, $"{where}: {part.Name} ({box}) is not whole below the body ({view}) in {client}");
        }
        if (body.ScrollableHeight > 0.5)
        {
            ScrollBar bar = Assert.IsType<ScrollBar>(body.Template.FindName("PART_VerticalScrollBar", body));
            Assert.True(bar.IsVisible, $"{where}: the body scrolls but the bar is not shown");
            Border track = Assert.IsType<Border>(bar.Template.FindName("ATrack", bar));
            Assert.True(track.ActualHeight > 40, $"{where}: the bar's track is {track.ActualHeight:0.#} long");
            Assert.True(bar.ActualWidth >= 12 && track.ActualWidth >= 6, $"{where}: the bar is {bar.ActualWidth:0.#} wide, its track {track.ActualWidth:0.#}");
        }
        foreach (TextBlock t in Looks.Walk(w).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0 && !InsideScroller(t)))
        {
            Rect box = Box(t, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5 && box.Top >= -0.5 && box.Bottom <= client.Height + 0.5, $"{where}: '{t.Text}' ({box}) is cut off outside the body ({client})");
        }
    }

    private static bool InsideScroller(DependencyObject e)
    {
        for (DependencyObject? p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is ScrollViewer) { return true; }
        }
        return false;
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void TheSetupNoticeKeepsItsQuestionAndLinesInViewAtItsSmallest(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 3840, 2160));
        foreach (BrandMode mode in PjLooks.All)
        {
            using IDisposable look = PjLooks.Force(mode);
            foreach (bool open in Opens)
            {
                SetupNoticeWindow w = new();
                PjLooks.Dress(w, mode);
                AtItsSmallest(w);
                w.AExact.IsExpanded = open;
                w.UpdateLayout();
                double wanted = w.AHeading.ActualHeight + (3 * BodyLine(w));
                CheckBody(w, w.AScroll, [w.ACancel, w.ASetUp], wanted, $"setup notice, {percent}%, {mode}, account {(open ? "open" : "closed")}");
                Assert.True(Box(w.AHeading, w).Bottom <= Box(w.AScroll, w).Bottom + 0.5, $"{mode}: the question is not in view");
                w.Close();
            }
        }
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public void SettingsKeepsFourLinesOfChoicesInViewAtItsSmallestWithAnErrorAndAnUpdateShowing(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 3840, 2160));
        foreach (BrandMode mode in PjLooks.All)
        {
            using IDisposable look = PjLooks.Force(mode);
            foreach ((bool problem, bool update) in Cases)
            {
                SettingsWindow w = new(new SnowflakeSettings(10, 12345, 0, 1, true, true), 0, signIn: null);
                w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);
                PjLooks.Dress(w, mode);
                Looks.ShowOutOfSight(w);
                if (problem)
                {
                    _ = w.APeople.Focus();
                    w.APeople.Text = "500";
                    _ = w.AClose.Focus();
                }
                if (update)
                {
                    _ = SettingsScenes.Answer(w, SharingProgramState.UpdateReady);   // as the sharing check shows it
                }
                AtItsSmallest(w);
                double wanted = 4 * BodyLine(w);
                CheckBody(w, w.AScroll, [w.AClose, w.ASave], wanted, $"settings, {percent}%, {mode}, error {problem}, update {update}");
                w.Close();
            }
        }
    });
}
