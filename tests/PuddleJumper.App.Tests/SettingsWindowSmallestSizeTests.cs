// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Xunit.Abstractions;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Settings as small as a screen makes it (1366 by 768 at 150% scaling for 100% text, at 100% scaling for bigger text), in the two busiest states it really reaches: its width grows with the text, so
/// the rows that end in a number box, its unit and the "i" never run off the side; every label, box and button is whole once scrolled to; the strips and the footer are whole below
/// the choices; and the choices keep at least a line of room. Pictures at 225% are written to the test output (<c>pictures</c> beside the test program), never to the repository.
/// </summary>
[Collection("TextScale")]   // the text size is process-wide: never beside a test that draws a window at 100%
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class SettingsWindowSmallestSizeTests(ITestOutputHelper output)
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);


    private static FrameworkElement Frame(Window w) => (FrameworkElement)VisualTreeHelper.GetChild(w, 0);

    private static Rect Box(FrameworkElement e, Window w) => e.TransformToAncestor(Frame(w)).TransformBounds(new Rect(e.RenderSize));

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (DependencyObject inner in Visuals(VisualTreeHelper.GetChild(root, i))) { yield return inner; }
        }
    }

    private static bool Inside(DependencyObject e, DependencyObject above)
    {
        for (DependencyObject? p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p))
        {
            if (ReferenceEquals(p, above)) { return true; }
        }
        return false;
    }

    /// <summary>The usable part of the smallest screen the family designs for: 1366 by 768 less its taskbar, at 150% scaling, or at 100% for a person who has made the text bigger.</summary>
    private static Rect SmallScreen(int percent) => percent > 100 ? new Rect(-30001, -30001, 1366, 720) : new Rect(-30001, -30001, 1366 / 1.5, 480);

    /// <summary>Shows the window on that screen, which makes it smaller than it was designed, in a set of colours.</summary>
    private static void ShowAtItsSmallest(PjSettings w, BrandMode mode)
    {
        PjLooks.Dress(w, mode);
        Looks.ShowOutOfSight(w);
        w.UpdateLayout();
    }

    private void CheckWhole(PjSettings w, string where)
    {
        Size client = Frame(w).RenderSize;
        Rect view = Box(w.AScroll, w);
        output.WriteLine($"{where}: window {w.ActualWidth:0}x{w.ActualHeight:0}, choices {view.Height:0} tall holding {w.AScroll.ExtentHeight:0}");
        Rect screen = SmallScreen(TextScale.Percent);
        Assert.True(w.ActualWidth <= screen.Width + 0.5 && w.ActualHeight <= screen.Height + 0.5, $"{where}: the window ({w.ActualWidth}x{w.ActualHeight}) is bigger than its screen ({screen.Size})");

        // the choices keep at least a line of body text in view, whatever is on show below them
        double line = w.ALimitPeople.FontFamily.LineSpacing * w.ALimitPeople.FontSize;
        Assert.True(view.Height >= line, $"{where}: the choices are {view.Height:0} tall, less than a line ({line:0})");

        // nothing runs off the side; outside the choices nothing is cut off below
        foreach (FrameworkElement e in Visuals(w).OfType<FrameworkElement>().Where(e => e.IsVisible && e is TextBlock or ButtonBase or TextBox))
        {
            Rect box = Box(e, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5, $"{where}: {e.GetType().Name} {e.Name} runs off the side ({box} in {client})");
            if (!Inside(e, w.AScroll) && !Inside(e, w.AStrips))
            {
                Assert.True(box.Top >= -0.5 && box.Bottom <= client.Height + 0.5, $"{where}: {e.GetType().Name} {e.Name} is cut off at the bottom ({box} in {client})");
            }
        }

        // every label, box and button of the choices is whole once scrolled to, and inside the choices across
        foreach (FrameworkElement part in Visuals(w.AScroll).OfType<FrameworkElement>().Where(e => e.IsVisible && e.Name.Length > 0 && e is TextBlock or ButtonBase or TextBox))
        {
            part.BringIntoView();
            w.UpdateLayout();
            Rect box = Box(part, w);
            Assert.True(box.Left >= view.Left - 0.5 && box.Right <= view.Right + 0.5, $"{where}: {part.Name} ({box}) runs off the side of the choices ({view})");
            if (box.Height <= view.Height + 0.5)
            {
                Assert.True(box.Top >= view.Top - 0.5 && box.Bottom <= view.Bottom + 0.5, $"{where}: {part.Name} ({box}) cannot be scrolled whole into view ({view})");
            }
            if (part is TextBlock t && t.Text.Length > 0)
            {
                Assert.True(t.ActualHeight >= t.FontSize, $"{where}: '{t.Text}' has no room");
            }
        }
        w.AScroll.ScrollToTop();
        w.UpdateLayout();

        // the words of a label beside a number box keep the 12 px gutter from it, the day's label too
        foreach ((TextBlock words, TextBox box) in new (TextBlock, TextBox)[] { (w.APeopleWords, w.APeople), (w.AMonthWords, w.AGB), (w.ADayLabel, w.ADay), (w.ASpeedWords, w.ASpeed) })
        {
            if (!words.IsVisible) { continue; }
            words.BringIntoView();
            w.UpdateLayout();
            if (Box(box, w).Top >= Box(words, w).Bottom - 0.5) { continue; }   // no room beside them: the box is on a line of its own
            double wordsRight = Box(words, w).Left + Math.Min(words.RenderSize.Width, words.DesiredSize.Width);
            Assert.True(Box(box, w).Left - wordsRight >= 12 - 0.6, $"{where}: the words of '{words.Text}' end {Box(box, w).Left - wordsRight:0.#} px before {box.Name}");
        }

        // the footer's buttons are whole, below the choices and the strips
        foreach (Button b in new[] { w.AClose, w.ASave })
        {
            Rect box = Box(b, w);
            Assert.True(box.Top >= view.Bottom - 0.5 && box.Bottom <= client.Height + 0.5 && box.Right <= client.Width + 0.5, $"{where}: {b.Name} ({box}) is not whole below the choices ({view}) in {client}");
        }
        foreach (ButtonBase b in Visuals(w).OfType<ButtonBase>().Where(b => b.IsVisible))
        {
            Rect outer = Box(b, w);
            foreach (TextBlock t in Visuals(b).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0))
            {
                Rect inner = Box(t, w);
                Assert.True(inner.Left >= outer.Left - 0.5 && inner.Right <= outer.Right + 0.5 && inner.Top >= outer.Top - 0.5 && inner.Bottom <= outer.Bottom + 0.5, $"{where}: '{t.Text}' is cut off by its button ({inner} in {outer})");
            }
        }
    }

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void SmallestSettingsKeepsEveryControlWhole(int percent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => SmallScreen(TextScale.Percent));
        foreach (BrandMode theme in PjLooks.All)   // high contrast too: its window edge makes the inside the narrowest
        {
            using IDisposable look = PjLooks.Force(theme);
            foreach (bool replaced in SettingsScenes.EitherWay)
            {
                PjSettings w = SettingsScenes.Busiest(Now, replaced);
                ShowAtItsSmallest(w, theme);
                if (percent > 100)
                {
                    Assert.True(w.ActualWidth > 512, $"{percent}%: the width ({w.ActualWidth}) did not grow with the text");
                }
                CheckWhole(w, $"{percent}% text, {theme}, {(replaced ? "replaced while open" : "a problem said")}");
                w.Close();
            }
        }
    });

    /// <summary>The longest note after a reset, with the line under it, at the largest text on a screen that is low as well.</summary>
    [Fact]
    public void TheNoteAfterAResetLeavesRoomForTheChoicesOnALowScreen() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(225);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 1366, 480));
        PjSettings w = new(Now, null);
        w.NotTheSavedOnes = true;
        w.AfterReset();
        w.AResetWait.Text = PjSettings.SaveWaitsText;
        w.AResetWait.Visibility = Visibility.Visible;
        ShowAtItsSmallest(w, BrandMode.Light);
        CheckWhole(w, "225% text, 480 high, after a reset");
        w.Close();
    });

    /// <summary>
    /// Every row of Settings' cards is one height at every text size, or two lines of it at the largest: a row with only a switch (Pause on battery, Open Puddle Jumper when I sign in to Windows) is as tall as one that ends in a number box
    /// and a switch, because the switch, the box and the "i" keep their heights in step with the text (TextScale).
    /// </summary>
    public static TheoryData<int, BrandMode> SizesAndLooks()
    {
        TheoryData<int, BrandMode> cases = new();
        foreach (int percent in new[] { 100, 150, 225 })
        {
            foreach (BrandMode mode in PjLooks.All) { cases.Add(percent, mode); }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(SizesAndLooks))]
    public void EveryRowOfTheCardsIsOneHeightAtEveryTextSize(int percent, BrandMode mode) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        using IDisposable look = PjLooks.Force(mode);
        PjSettings w = new(Now with { CapGB = 50 }, 20);
        PjLooks.Dress(w, mode);
        SettingsScenes.Whole(w);
        Looks.ShowOutOfSight(w);
        CheckBox[] switches = [w.ALimitPeople, w.ALimitMonth, w.ASpread, w.ALimitSpeed, w.APause, w.AMetered, w.AOnTop, w.AKeepLogs, w.ACheckReleases];
        FrameworkElement[] rows = [.. switches.Where(s => s.IsVisible).Select(s => s.Parent as EdgeRow ?? (FrameworkElement)s)];
        Assert.True(rows.Length >= 4, $"{percent}%: only {rows.Length} rows are on show");
        double height = 32.0 * percent / 100, twoLines = (2 * height) + 12;   // at the largest text a number box goes under its words
        foreach (FrameworkElement row in rows)
        {
            output.WriteLine($"{percent}%: {row.Name} row {row.ActualHeight:0.#}");
            Assert.Equal(percent > 150 && row.ActualHeight > height + 1 ? twoLines : height, row.ActualHeight, 0.7);
        }
        foreach (TextBox box in new[] { w.APeople, w.AGB, w.ASpeed })
        {
            Assert.True(box.ActualHeight >= 32.0 * percent / 100 - 0.6, $"{percent}%: {box.Name} is {box.ActualHeight:0.#} tall, short of the control height at this text size");
        }
        w.Close();
    });

    [Fact]
    public void ThePicturesAtItsSmallestAt225PercentAreDrawn() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string folder = Design.Scenes.OutFolder ?? Path.Join(AppContext.BaseDirectory, "pictures");
        using IDisposable size = TextScale.Force(225);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => SmallScreen(TextScale.Percent));
        foreach ((string name, BrandMode mode) in new[] { ("light", BrandMode.Light), ("dark", BrandMode.Dark), ("high-contrast", BrandMode.HighContrast) })
        {
            using IDisposable theme = PjLooks.Force(mode);
            foreach (bool replaced in SettingsScenes.EitherWay)
            {
                string stem = $"settings-smallest-225-{name}" + (replaced ? "-replaced" : string.Empty);
                PjSettings w = SettingsScenes.Busiest(Now, replaced);
                ShowAtItsSmallest(w, mode);
                BitmapSource picture = Looks.Picture(w, 1, Design.Scenes.Backdrop(mode));
                Design.PictureChecks.AssertDrawnAndLegible(w, picture, stem);
                Design.Scenes.SaveWindow(w, picture, Path.Join(folder, stem + ".png"), Design.Scenes.Backdrop(mode));
                output.WriteLine($"{stem}: {w.ActualWidth:0}x{w.ActualHeight:0}, written to {folder}");
                w.Close();
            }
        }
    });
}
