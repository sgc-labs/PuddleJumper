// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The real Settings window, drawn as WPF draws it in the three colour sets, to compare with the design's picture of it (<c>settings-*.png</c>). With
/// <c>PJ_DESIGN_OUT</c> set the pictures are written there; otherwise the tests only check that the real window draws, in every set, at a normal and the biggest text size.
/// </summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class RealSettingsPicturesTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static readonly bool[] OpenOrNot = [false, true];

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>The real window in a set, shown out of sight and as tall as it wants to be (the picture is the whole of it).</summary>
    internal static SettingsWindow Shown(BrandMode mode, bool notesOpen, bool problem, bool standard = false, bool? signIn = null, SharingProgramState sharing = SharingProgramState.UpToDate, int speedMbit = 0, bool ownOff = false, SnowflakeSettings? settings = null)
    {
        using IDisposable theme = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        SettingsWindow w = SettingsWindowTests.ShippedWindow(() => new(settings ?? Now, speedMbit, signIn: signIn) { ReadSharingProgram = _ => Task.FromResult(sharing) });   // a sign-in choice only from the installed copy (MainWindow.NewSettingsWindow): null hides the switch; the Countries card is hidden, as in the app (#249)
        SettingsScenes.Whole(w);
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
        if (!problem)
        {
            // the picture is of an installed copy: it has its own removal button, and the countries it can read
            w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);
            w.ReadCountries = (_, _) => Task.FromResult<GeoIpReport?>(new GeoIpReport(GeoIpState.Current, new DateTime(2026, 12, 1), Fixable: false));
        }
        if (standard) { w.ForStandardAccount(); }
        if (ownOff) { w.WithoutOwnChoices(UnelevatedStart.RestartFailedNote); }
        Looks.ShowOutOfSight(w);
        if (problem)
        {
            // as the window says it once a person has typed it and moved on: the message directly under the box, the box's error edge (the focus ring would be drawn over it, so the keyboard is on Close), Save off
            _ = w.APeople.Focus();
            w.APeople.Text = "500";
            _ = w.AClose.Focus();
            w.UpdateLayout();
        }
        if (notesOpen)
        {
            foreach (ToggleButton glyph in Looks.Walk(w).OfType<ToggleButton>().Where(t => t.Style == t.TryFindResource("Brand.Style.InfoGlyph"))) { glyph.IsChecked = true; }
            w.UpdateLayout();
        }
        return w;
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRemoveButtonHasAnOutlineInItsTextColour(BrandMode mode) => Sta.Run(() =>
    {
        SettingsWindow w = Shown(mode, notesOpen: false, problem: false);
        Button remove = w.ARemoveAll;
        {
            SolidColorBrush edge = Assert.IsType<SolidColorBrush>(remove.BorderBrush);
            Assert.True(remove.BorderThickness.Left >= 1);
            Assert.NotEqual(Colors.Transparent, edge.Color);
            Assert.Equal(Assert.IsType<SolidColorBrush>(remove.Foreground).Color, edge.Color);   // the outline is the label's colour: Windows' text colour in high contrast
            if (mode == BrandMode.HighContrast) { Assert.Equal(Scenes.HighContrastBlack.Single(k => Equals(k.Key, SystemColors.WindowTextColorKey)).Colour, edge.Color); }
        }
        // and it is drawn: the window's picture is not the same with the outlines taken off
        BitmapSource with = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        w.ARemoveAll.BorderBrush = Brushes.Transparent;
        w.UpdateLayout();
        BitmapSource without = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        byte[] a = new byte[with.PixelWidth * with.PixelHeight * 4], b = new byte[a.Length];
        with.CopyPixels(a, with.PixelWidth * 4, 0);
        without.CopyPixels(b, without.PixelWidth * 4, 0);
        Assert.False(a.AsSpan().SequenceEqual(b), "the Remove button is drawn the same without its outline");
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void BothPicturesDrawAndOpenNotesCheckGlyphsAndAddHeight(BrandMode mode) => Sta.Run(() =>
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
            if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-settings-{(open ? "open" : "closed")}-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
            w.Close();
        }
        Assert.True(heights[true] > heights[false], "opening the notes should add their sentences to the window");
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowOfACopyWithAdministratorRightsDraws(BrandMode mode) => Sta.Run(() =>
    {
        SettingsWindow w = Shown(mode, notesOpen: false, problem: false, signIn: true, ownOff: true);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        AssertDrawn(picture, w);
        Assert.Equal(Visibility.Visible, w.AStandardNote.Visibility);
        if (Scenes.OutFolder is { } folder)
        {
            string file = System.IO.Path.Join(folder, $"real-settings-administrator-{Scenes.Slug(mode)}.png");
            Scenes.SaveWindow(w, picture, file, Scenes.Backdrop(mode));
        }
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowOfAStandardAccountDraws(BrandMode mode) => Sta.Run(() =>
    {
        // with every limit on, so that the lines under the switches are there
        SnowflakeSettings limited = Now with { CapGB = 100, CapSpread = true };
        SettingsWindow w = Shown(mode, notesOpen: false, problem: false, standard: true, speedMbit: 10, settings: limited);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        AssertDrawn(picture, w);
        Assert.Equal(Visibility.Visible, w.AStandardNote.Visibility);
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-settings-standard-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowWithTheSignInSwitchDraws(BrandMode mode) => Sta.Run(() =>
    {
        // the installed copy, as MainWindow.NewSettingsWindow opens it: the "Window" card has its last row, with the switch on
        SettingsWindow w = Shown(mode, notesOpen: false, problem: false, signIn: true);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        AssertDrawn(picture, w, [w.ALimitPeople, w.ASignIn, w.ASignInNote, w.AKeepLogs]);
        Assert.All(new FrameworkElement[] { w.AWindowTitle, w.AWindowCard, w.ASignInRow }, e => Assert.Equal(Visibility.Visible, e.Visibility));
        Assert.True(w.ASignIn.IsChecked);
        Assert.Equal("Open Puddle Jumper when I sign in to Windows", w.ASignIn.Content);
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-settings-sign-in-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowBeforeTheSharingProgramIsUpdatedDraws(BrandMode mode) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        foreach (int text in (ReadOnlySpan<int>)[100, 225])
        {
            using IDisposable size = TextScale.Force(text);
            SettingsWindow w = Shown(mode, notesOpen: false, problem: false, sharing: SharingProgramState.UpdateReady, speedMbit: 8);
            Assert.True(Sta.Until(() => w.ASpeedUnknown.IsVisible));   // the speed and the metered switch both say what comes first
            Assert.False(w.ALimitSpeed.IsEnabled);
            w.UpdateLayout();
            BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
            AssertDrawn(picture, w);
            if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-settings-old-program-{(text == 100 ? "" : text + "-")}{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
            w.Close();
        }
    });

    [Fact]
    public void WithNoSignInChoiceItsRowIsHiddenAndTheOthersStay() => Sta.Run(() =>
    {
        // the other pictures are of a copy with no sign-in choice: its row, with the line above it, is not drawn there
        SettingsWindow w = Shown(BrandMode.Light, notesOpen: false, problem: false);
        Assert.Equal(Visibility.Collapsed, w.ASignInRow.Visibility);
        Assert.All(new FrameworkElement[] { w.AWindowTitle, w.ATheme, w.AOnTop }, e => Assert.True(e.IsVisible));
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowDrawsAWrongNumberUnderItsBoxWithSaveOff(BrandMode mode) => Sta.Run(() =>
    {
        SettingsWindow w = Shown(mode, notesOpen: false, problem: true);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        AssertDrawn(picture, w);
        System.Windows.Rect said = Inside(w.APeopleError, w), box = Inside(w.APeople, w);
        Assert.True(said.Height > 10 && said.Top >= box.Bottom - 0.5 && said.Top - box.Bottom <= 40, $"the message is not directly under its box: {said} {box}");
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);   // nothing in the strip above the footer
        Assert.False(w.ASave.IsEnabled);
        Assert.True(Sgc.Shell.Design.InputError.GetHasError(w.APeople));
        Looks.Pixels pixels = new(picture);
        Color back = pixels.At(2, 2);   // the window's own colour, at its corner
        Assert.True(pixels.NotBackground(back, (int)said.Left, (int)said.Top, (int)said.Right, (int)said.Bottom) > 100, "the message is not drawn");
        // the error edge is drawn: the picture changes when the box's flag is taken off
        Sgc.Shell.Design.InputError.SetHasError(w.APeople, false);
        w.UpdateLayout();
        BitmapSource plain = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        byte[] a = new byte[picture.PixelWidth * picture.PixelHeight * 4], b = new byte[a.Length];
        picture.CopyPixels(a, picture.PixelWidth * 4, 0);
        plain.CopyPixels(b, plain.PixelWidth * 4, 0);
        Assert.False(a.AsSpan().SequenceEqual(b), "the box is drawn the same with and without its error edge");
        Sgc.Shell.Design.InputError.SetHasError(w.APeople, true);
        w.UpdateLayout();
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-settings-problem-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowDrawsTheUpdatedNoticeFirstWithEverythingElseGreyed(BrandMode mode) => Sta.Run(() =>
    {
        SettingsWindow w = Shown(mode, notesOpen: false, problem: false);
        w.ShowUpdatedWhileOpen(replaced: true);
        w.UpdateLayout();
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        AssertDrawn(picture, w);
        System.Windows.Rect notice = Inside(w.AStale, w), choices = Inside(w.AScroll, w);
        Assert.True(notice.Height > 20 && notice.Bottom <= choices.Top + 0.5, $"the notice is not above the choices: {notice} {choices}");
        Assert.False(w.ASave.IsEnabled);
        Looks.Pixels pixels = new(picture);
        Color back = pixels.At(2, 2);
        Assert.True(pixels.NotBackground(back, (int)notice.Left, (int)notice.Top, (int)notice.Right, (int)notice.Bottom) > 100, "the notice is not drawn");
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-settings-updated-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void DrawnTextMeetsTheContrastMinimum(BrandMode mode) => Sta.Run(() =>
    {
        SettingsWindow w = Shown(mode, notesOpen: true, problem: true);
        Looks.LayOutAt(w, 1);   // the boxes read below are then the picture's
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        Looks.Pixels pixels = new(picture);
        // the strongest pixel of each text against the colour it sits on (the commonest in its own box: the card, not the window behind it): what a person reads, not what the resources say.
        // 4.5 is the WCAG minimum for text, and the label is measured on the words alone, not the switch beside them
        foreach ((string name, FrameworkElement element) in new (string, FrameworkElement)[]
        {
            ("a label", TextOf(w.ALimitPeople)), ("another label", TextOf(w.APause)), ("a note behind an i", w.ASpeedNote), ("the wrong-number message", w.APeopleErrorText), ("the logs note", w.ALogsNote),
        })
        {
            (double best, int marks) = Measure(pixels, Inside(element, w));
            Assert.True(marks >= 20, $"{mode}: {name} is not drawn ({marks} marks)");
            Assert.True(best >= 4.5, $"{mode}: {name} is drawn with a contrast of only {best:0.0} to 1");
        }
        w.Close();
    });

    [Fact]
    public void FadedTextFailsTheContrastMeasure() => Sta.Run(() =>
    {
        // the test above is worth something only if a faded text fails it: here one does
        SettingsWindow w = Shown(BrandMode.Light, notesOpen: false, problem: false);
        FrameworkElement label = TextOf(w.ALimitPeople);
        label.Opacity = 0.3;
        Looks.LayOutAt(w, 1);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(BrandMode.Light));
        (double best, int marks) = Measure(new Looks.Pixels(picture), Inside(label, w));
        Assert.True(marks >= 20, "the faded label should still be drawn");
        Assert.True(best < 4.5, $"a label at 30% opacity scored {best:0.0}: the measure cannot tell");
        w.Close();
    });


    [Theory]
    [MemberData(nameof(Modes))]
    public void OpenAndClosedInfoGlyphsDifferInShape(BrandMode mode) => Sta.Run(() =>
    {
        // not by colour alone (first review): the closed glyph is the outlined "i", the open one the solid "i", in the glyph's own template, and each is really drawn
        foreach (bool open in OpenOrNot)
        {
            SettingsWindow w = Shown(mode, open, problem: false);
            Looks.LayOutAt(w, 1);
            BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
            Looks.Pixels pixels = new(picture);
            foreach (ToggleButton glyph in Looks.Walk(w).OfType<ToggleButton>().Where(IsGlyph).Where(g => g.IsVisible))   // the hidden Countries card has none to draw
            {
                FrameworkElement icon = (FrameworkElement)glyph.Template.FindName("AIcon", glyph);
                Visibility Part(string name) => ((UIElement)glyph.Template.FindName(name, glyph)).Visibility;
                // the outlined "i" closed, the same "i" cut out of a solid disc open: never a cross
                Assert.Equal(open ? (Visibility.Collapsed, Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Visible, Visibility.Collapsed), (Part("AOutline"), Part("ALetter"), Part("ASolid")));
                (_, int marks) = Measure(pixels, Inside(icon, w));
                Assert.True(marks >= 10, $"{mode}: the {(open ? "open" : "closed")} glyph is not drawn");
            }
            w.Close();
        }
    });

    [Fact]
    public void TheRealSettingsWindowAtTheBiggestTextDraws() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        // the busiest the window gets: with a problem said, and once this copy was replaced while it was open
        foreach (bool updatedWhileOpen in OpenOrNot)
        {
            SettingsWindow w = Shown(BrandMode.Light, notesOpen: false, problem: true);
            w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);   // the installed copy's removal
            if (updatedWhileOpen) { w.ShowUpdatedWhileOpen(replaced: true); }   // as the window shows it: everything but Close and the notice's button greyed out
            else { w.Say(SettingsScenes.ProblemSaid, isProblem: true); }
            FrameworkElement strip = updatedWhileOpen ? w.AStale : w.AProblem;
            w.UpdateLayout();
            Assert.Equal(ScrollAccess.NeedsScrolling(w.AScroll.ScrollableHeight), w.AScroll.IsTabStop);   // if the choices scroll the keyboard can reach them, and if not (a pixel of rounding is not scrolling) nothing is a stop
            BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(BrandMode.Light));
            AssertDrawn(picture, w);
            System.Windows.Rect at = Inside(strip, w), save = Inside(w.ASave, w);
            Assert.True(at.Bottom <= save.Top + 0.5, $"the strip is over the footer: {at} {save}");
            Assert.Equal(updatedWhileOpen, w.AProblem.Visibility == Visibility.Collapsed);   // never both
            Assert.True(save.Bottom <= w.RenderSize.Height + 0.5, "the footer is cut off");
            Assert.All(new FrameworkElement[] { strip, w.ASave }, e => Assert.True(Inside(e, w).Right <= w.RenderSize.Width + 0.5, $"{e.Name} goes past the right edge"));
            if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, updatedWhileOpen ? "real-settings-225-light.png" : "real-settings-225-problem-light.png"), Scenes.Backdrop(BrandMode.Light)); }
            w.Close();
        }
    });

    /// <summary>
    /// A notice above the choices, as a person sees it at the window's own size: with the choices at their top, half way and at their end, where a card is cut off below the notice and not against it.
    /// In every set of colours at 100%, and at 225% text in the light one.
    /// </summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void ANoticeAboveTheChoicesDrawsWhereverTheyAreScrolled(BrandMode mode) => Sta.Run(() =>
    {
        foreach (int text in mode == BrandMode.Light ? (ReadOnlySpan<int>)[100, 150, 225] : [100])
        {
            using IDisposable size = TextScale.Force(text);
            foreach (string which in (ReadOnlySpan<string>)["reset", "unseen", "updated"])
            {
                SettingsWindow w = Shown(mode, notesOpen: false, problem: false, signIn: true);
                w.SizeToContent = System.Windows.SizeToContent.Manual;
                w.Height = 662;
                FrameworkElement notice = which == "updated" ? w.AStale : w.AReset;
                w.NotTheSavedOnes = which == "unseen";
                if (which == "unseen") { (w.AResetWait.Text, w.AResetWait.Visibility) = (SettingsWindow.SaveWaitsText, System.Windows.Visibility.Visible); }
                if (which != "updated") { w.AfterReset(); }
                else { w.ShowUpdatedWhileOpen(replaced: true); }
                if (which == "unseen") { w.ASave.IsEnabled = false; }
                w.UpdateLayout();
                Assert.True(w.AScroll.ScrollableHeight > 100, "the choices do not scroll");
                foreach ((string where, double part) in new[] { ("top", 0.0), ("middle", 0.37), ("end", 1.0) })
                {
                    w.AScroll.ScrollToVerticalOffset(w.AScroll.ScrollableHeight * part);
                    w.UpdateLayout();
                    BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
                    Looks.Pixels pixels = new(picture);
                    System.Windows.Rect strip = new(0, Inside(notice, w).Bottom + 1, Inside(w.AScroll, w).Width, 10);
                    Assert.Equal(0, pixels.NotBackground(pixels.At((int)strip.Width / 2, (int)strip.Top + 4), (int)strip.Left + 30, (int)strip.Top, (int)strip.Right - 30, (int)strip.Bottom));   // the room below it is empty
                    if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Join(folder, $"real-settings-notice-{which}-{where}{(text == 100 ? "" : "-" + text)}-{Scenes.Slug(mode)}.png")); }
                }
                w.Close();
            }
        }
    });

    private static bool IsGlyph(ToggleButton t) => t.Style == t.TryFindResource("Brand.Style.InfoGlyph");

    /// <summary>The box an element takes in the window's picture, the title bar with it, in device-independent pixels.</summary>
    private static System.Windows.Rect Inside(FrameworkElement element, SettingsWindow w) =>
        element.TransformToAncestor((Visual)VisualTreeHelper.GetChild(w, 0)).TransformBounds(new System.Windows.Rect(element.RenderSize));

    /// <summary>The words of a control: itself if it is a text, otherwise the first text drawn inside it (a switch's label, not its track).</summary>
    private static FrameworkElement TextOf(FrameworkElement element) =>
        element as TextBlock ?? Descendants(element).OfType<TextBlock>().First(t => t.Text.Length > 0);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject inner in Descendants(child)) { yield return inner; }
        }
    }

    /// <summary>
    /// How strongly a box is drawn: the best contrast of any pixel in it against the colour it sits on (the commonest in the box), and how many pixels are not that colour.
    /// </summary>
    private static (double Best, int Marks) Measure(Looks.Pixels pixels, System.Windows.Rect box)
    {
        Dictionary<Color, int> seen = [];
        int x0 = Math.Max(0, (int)box.Left), x1 = Math.Min(pixels.Width, (int)Math.Ceiling(box.Right));
        int y0 = Math.Max(0, (int)box.Top), y1 = Math.Min(pixels.Height, (int)Math.Ceiling(box.Bottom));
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                Color c = pixels.At(x, y);
                seen[c] = seen.GetValueOrDefault(c) + 1;
            }
        }
        if (seen.Count == 0) { return (1, 0); }
        Color ground = seen.MaxBy(p => p.Value).Key;
        double best = 1;
        foreach (Color c in seen.Keys) { best = Math.Max(best, Looks.Ratio(ground, c)); }
        return (best, seen.Where(p => p.Key != ground).Sum(p => p.Value));
    }

    /// <summary>
    /// The picture is of a window that was really drawn: its colour is its own, and the words are on it. It is not enough that something is not the window's colour (a card's own colour
    /// and its border alone would be): the label of the first switch and the note under the logs are each measured, in their own box. The window is left laid out for
    /// the picture's 100%, so a box read from it is the same box in the picture.
    /// </summary>
    private static void AssertDrawn(BitmapSource picture, SettingsWindow w, FrameworkElement[]? words = null)
    {
        PictureChecks.AssertOneMainButton(w, "Settings");
        Assert.Equal(96, picture.DpiX, 3);
        Looks.LayOutAt(w, 1);
        Assert.True(picture.PixelWidth > 300 && picture.PixelHeight > 300);
        Looks.Pixels pixels = new(picture);
        Color back = pixels.At(2, 2);
        int marks = pixels.NotBackground(back, 0, 0, pixels.Width, pixels.Height);
        Assert.True(marks > pixels.Width * pixels.Height / 40, $"the picture of {w.Title} is nearly blank ({marks} marks)");
        foreach (FrameworkElement text in (words ?? [w.ALimitPeople, w.APause, w.AKeepLogs]).Select(TextOf))
        {
            Assert.True(Measure(pixels, Inside(text, w)).Marks >= 20, $"the words of {text.Name} or its switch are not drawn in the picture of {w.Title}");
        }
    }
}
