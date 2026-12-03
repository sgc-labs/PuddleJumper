// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The real Settings window, drawn as WPF draws it in the three colour sets (issue #230), to compare with the design's picture of it (<c>settings-*.png</c>). With
/// <c>PJ_DESIGN_OUT</c> set the pictures are written there; otherwise the tests only check that the real window draws, in every set, at a normal and the biggest text size.
/// </summary>
public sealed class RealSettingsPicturesTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static readonly bool[] OpenOrNot = [false, true];

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>The real window in a set, shown out of sight and as tall as it wants to be (the picture is the whole of it).</summary>
    internal static SettingsWindow Shown(BrandMode mode, bool notesOpen, bool problem)
    {
        using IDisposable theme = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        SettingsWindow w = new(Now, 0);
        w.MaxHeight = double.PositiveInfinity;
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack)
            {
                w.Resources[key] = colour;
            }
        }
        else
        {
            Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);
        }
        if (problem)
        {
            w.AProblem.Visibility = Visibility.Visible;
            w.AProblem.Text = "Choose between 1 and 200 people at once, or turn the limit off.";
        }
        Looks.ShowOutOfSight(w);
        if (notesOpen)
        {
            foreach (ToggleButton glyph in Looks.Walk(w).OfType<ToggleButton>().Where(t => t.Style == t.TryFindResource("Brand.Style.InfoGlyph"))) { glyph.IsChecked = true; }
            w.UpdateLayout();
        }
        return w;
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowDrawsClosedAndWithItsNotesOpen(BrandMode mode) => Sta.Run(() =>
    {
        Dictionary<bool, int> heights = [];
        foreach (bool open in OpenOrNot)
        {
            SettingsWindow w = Shown(mode, open, problem: false);
            BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
            AssertDrawn(picture, w);
            heights[open] = picture.PixelHeight;
            // the notes behind the "i" buttons are sentences that were not on show, so the open window is taller, and shows the one shape for open
            Assert.Equal(open, Looks.Walk(w).OfType<ToggleButton>().Where(IsGlyph).All(g => g.IsChecked == true));
            if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Combine(folder, $"real-settings-{(open ? "open" : "closed")}-{Scenes.Slug(mode)}.png")); }
            w.Close();
        }
        Assert.True(heights[true] > heights[false], "opening the notes should add their sentences to the window");
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowDrawsItsProblemAboveTheFooter(BrandMode mode) => Sta.Run(() =>
    {
        SettingsWindow w = Shown(mode, notesOpen: false, problem: true);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        AssertDrawn(picture, w);
        System.Windows.Rect problem = Inside(w.AProblem, w), save = Inside(w.ASave, w);
        Assert.True(problem.Height > 10 && problem.Bottom <= save.Top + 0.5, $"the problem is not above the footer: {problem} {save}");
        Looks.Pixels pixels = new(picture);
        Color back = pixels.At(2, 2);   // the window's own colour, at its corner
        Assert.True(pixels.NotBackground(back, (int)problem.Left, (int)problem.Top, (int)problem.Right, (int)problem.Bottom) > 100, "the problem sentence is not drawn");
        if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Combine(folder, $"real-settings-problem-{Scenes.Slug(mode)}.png")); }
        w.Close();
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    public void TheTextOfTheRealSettingsWindowIsReadableAsDrawnInLightAndDark(BrandMode mode) => Sta.Run(() =>
    {
        SettingsWindow w = Shown(mode, notesOpen: true, problem: true);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        Looks.Pixels pixels = new(picture);
        Color back = pixels.At(2, 2);
        // the strongest pixel of each text, against the window's own colour: what a person reads, not what the resources say (4.5 is the WCAG minimum for text)
        foreach ((string name, FrameworkElement element) in new (string, FrameworkElement)[] { ("a label", w.ALimitPeople), ("a note behind an i", w.ASpeedNote), ("the problem", w.AProblem), ("the logs note", w.ALogsNote) })
        {
            System.Windows.Rect box = Inside(element, w);
            double best = 1;
            for (int y = Math.Max(0, (int)box.Top); y < Math.Min(pixels.Height, (int)box.Bottom); y++)
            {
                for (int x = Math.Max(0, (int)box.Left); x < Math.Min(pixels.Width, (int)box.Right); x++) { best = Math.Max(best, Looks.Ratio(back, pixels.At(x, y))); }
            }
            Assert.True(best >= 4.5, $"{mode}: {name} is drawn with a contrast of only {best:0.0} to 1");
        }
        w.Close();
    });

    [Fact]
    public void TheRealSettingsWindowAtTheBiggestTextDraws() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        SettingsWindow w = Shown(BrandMode.Light, notesOpen: false, problem: true);
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);   // the installed copy's second removal
        w.AStale.Visibility = Visibility.Visible;   // and an update while it was open, and sharing to update: the busiest the window gets
        w.AStaleText.Text = UpdatedWhileOpen.Sentence;
        w.AUpdate.Visibility = Visibility.Visible;
        w.AUpdateText.Text = SettingsWindow.SharingUpdateText;
        w.UpdateLayout();
        Assert.Equal(w.AScroll.ScrollableHeight > 0, w.AScroll.IsTabStop);   // if the choices scroll the keyboard can reach them, and if not nothing is a stop
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(BrandMode.Light));
        AssertDrawn(picture, w);
        // what the strips say is drawn above the footer: the three strips are all inside the window, and none is over another
        System.Windows.Rect stale = Inside(w.AStale, w), update = Inside(w.AUpdate, w), problem = Inside(w.AProblem, w), save = Inside(w.ASave, w);
        Assert.True(stale.Bottom <= update.Top + 0.5 && update.Bottom <= problem.Top + 0.5 && problem.Bottom <= save.Top + 0.5, $"the strips overlap: {stale} {update} {problem} {save}");
        Assert.True(save.Bottom <= ((FrameworkElement)w.Content).RenderSize.Height + 0.5, "the footer is cut off");
        Assert.All(new FrameworkElement[] { w.AStale, w.AUpdate, w.AProblem, w.ASave }, e => Assert.True(Inside(e, w).Right <= ((FrameworkElement)w.Content).RenderSize.Width + 0.5, $"{e.Name} goes past the right edge"));
        if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Combine(folder, "real-settings-225-light.png")); }
        w.Close();
    });

    private static bool IsGlyph(ToggleButton t) => t.Style == t.TryFindResource("Brand.Style.InfoGlyph");

    /// <summary>The box an element takes inside the window's content, in device-independent pixels.</summary>
    private static System.Windows.Rect Inside(FrameworkElement element, SettingsWindow w) =>
        element.TransformToAncestor((Visual)w.Content).TransformBounds(new System.Windows.Rect(element.RenderSize));

    /// <summary>The picture is of a window that was really drawn: its colour is its own, and there is writing on it (not one flat colour).</summary>
    private static void AssertDrawn(BitmapSource picture, SettingsWindow w)
    {
        Assert.True(picture.PixelWidth > 300 && picture.PixelHeight > 300);
        Looks.Pixels pixels = new(picture);
        Color back = pixels.At(2, 2);
        int marks = pixels.NotBackground(back, 0, 0, pixels.Width, pixels.Height);
        Assert.True(marks > pixels.Width * pixels.Height / 40, $"the picture of {w.Title} is nearly blank ({marks} marks)");
    }
}
