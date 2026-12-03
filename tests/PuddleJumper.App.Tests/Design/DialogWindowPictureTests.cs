// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The setup notice and the confirmation questions as the real windows draw them (not the mock-ups), so the pictures can be compared with
/// <c>docs/design/dialogs-*.png</c> (issue #230). Set <c>PJ_DESIGN_OUT</c> to a folder to write <c>real-setup-notice-*.png</c> and <c>real-confirm-*.png</c>; without it the
/// tests only check that the windows draw in every set, the high contrast one with Windows' own colours stood in.
/// </summary>
public sealed class DialogWindowPictureTests
{
    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>Gives a window built in a high contrast set the colours of "High contrast black", which a test cannot switch on for real.</summary>
    private static void StandIn(Window w, BrandMode mode)
    {
        if (mode != BrandMode.HighContrast) { return; }
        foreach ((object key, System.Windows.Media.Color colour) in Scenes.HighContrastBlack)
        {
            w.Resources[key] = colour;
        }
    }

    private static string FileName(string name) => System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    /// <summary>The least contrast the smallest text may have against what is behind it (WCAG's 4.5 to 1).</summary>
    private const double LeastContrast = 4.5;

    private static Rect Bounds(Window w, FrameworkElement e) => e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));

    private static string Describe(FrameworkElement e) => e is TextBlock t ? "\"" + t.Text[..Math.Min(30, t.Text.Length)] + "\"" : e.GetType().Name + " " + (e as ContentControl)?.Content;

    /// <summary>
    /// What the picture must show, read from its pixels and the drawn tree: every word that is on show is inside the window (or in a scroll area that scrolls), is drawn and has
    /// at least <see cref="LeastContrast"/> to 1 against what is behind it, and the buttons are whole and inside the window.
    /// </summary>
    private static void AssertDrawnAndLegible(Window w, BitmapSource picture, string name)
    {
        Looks.Pixels pixels = new(picture);
        Rect window = new(0, 0, w.RenderSize.Width, w.RenderSize.Height);
        Assert.True(picture.PixelWidth >= (int)Math.Floor(window.Width) && picture.PixelHeight >= (int)Math.Floor(window.Height), $"{name}: the picture is smaller than the window");
        int measured = 0;
        foreach (FrameworkElement e in DrawnTree.Below(w).OfType<FrameworkElement>().Where(x => x.IsVisible && x.ActualWidth > 0 && x.ActualHeight > 0))
        {
            bool text = e is TextBlock t && t.Text.Any(char.IsLetterOrDigit);
            if (!text && e is not ButtonBase) { continue; }
            ScrollViewer? scroller = DrawnTree.Ancestors(e).OfType<ScrollViewer>().FirstOrDefault();
            Rect box = Bounds(w, e);
            if (scroller is { ScrollableHeight: > 0 })
            {
                if (!Bounds(w, scroller).Contains(box)) { continue; }   // scrolled out of view: the person scrolls to it; what is in view is measured
            }
            else
            {
                Assert.True(box.Left >= -1 && box.Top >= -1 && box.Right <= window.Right + 1 && box.Bottom <= window.Bottom + 1, $"{name}: {Describe(e)} is cut off by the window's edge ({box} in {window})");
            }
            if (!text) { continue; }
            double ratio = BestContrast(pixels, box);
            Assert.True(ratio >= LeastContrast, $"{name}: {Describe(e)} is drawn with contrast {ratio:0.0} to 1, below {LeastContrast}");
            measured++;
        }
        Assert.True(measured >= 2, $"{name}: only {measured} pieces of text could be measured");
    }

    /// <summary>The strongest contrast between any pixel in the box and the colour most of the box is: where text is drawn, that is the text against its background.</summary>
    private static double BestContrast(Looks.Pixels pixels, Rect box)
    {
        int x0 = Math.Max(0, (int)Math.Floor(box.Left)), y0 = Math.Max(0, (int)Math.Floor(box.Top));
        int x1 = Math.Min(pixels.Width, (int)Math.Ceiling(box.Right)), y1 = Math.Min(pixels.Height, (int)Math.Ceiling(box.Bottom));
        Dictionary<Color, int> counts = [];
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                Color c = pixels.At(x, y);
                counts[c] = counts.GetValueOrDefault(c) + 1;
            }
        }
        if (counts.Count == 0) { return 0; }
        Color back = counts.MaxBy(p => p.Value).Key;
        return counts.Keys.Max(c => Looks.Ratio(c, back));
    }

    private static void Draw(Window w, BrandMode mode, string name, int text = 100)
    {
        using IDisposable size = TextScale.Force(text);
        StandIn(w, mode);
        Looks.ShowOutOfSight(w);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        AssertDrawnAndLegible(w, picture, $"{name}-{Scenes.Slug(mode)}-{text}");
        if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Combine(folder, $"{name}-{Scenes.Slug(mode)}.png")); }
        w.Close();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSetupNoticeDrawsInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(mode);
        Draw(new SetupNoticeWindow(), mode, "real-setup-notice");
        SetupNoticeWindow open = new();
        open.AExact.IsExpanded = true;
        Draw(open, mode, "real-setup-notice-open");
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealConfirmationsDrawInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(mode);
        Draw(new ConfirmWindow(ConfirmCopy.RemoveSharing), mode, "real-confirm");
        ConfirmWindow open = new(ConfirmCopy.RemoveApp(UninstallKind.Package));
        open.AMore.IsExpanded = true;
        Draw(open, mode, "real-confirm-remove-app-open");
        Draw(ConfirmWindow.Notice(AppUninstall.PressUninstall), mode, "real-confirm-notice");
        Draw(new ConfirmWindow(ConfirmCopy.UpdateCountries("Update the list of countries")), mode, "real-confirm-countries");
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)   // and every question the app really asks, with its Learn more closed and then open
        {
            Draw(new ConfirmWindow(q.Copy), mode, "real-confirm-" + FileName(q.Name));
            ConfirmWindow all = new(q.Copy);
            all.AMore.IsExpanded = true;
            Draw(all, mode, "real-confirm-" + FileName(q.Name) + "-open");
        }
    });

    /// <summary>A small work area (as on CI's screen): the text scrolls, the buttons stay whole below it, and what is in view is drawn with its contrast.</summary>
    [Fact]
    public void TheRealWindowsDrawOnASmallScreenWithTheTextScrollingAndTheButtonsInView() => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(BrandMode.Light);
        SetupNoticeWindow notice = new() { MaxHeight = 320 };
        notice.AExact.IsExpanded = true;
        Draw(notice, BrandMode.Light, "real-setup-notice-small");
        ConfirmCopies.Real tor = ConfirmCopies.Questions.First(q => q.Name == "Tor unreadable warning");
        ConfirmWindow warning = new(tor.Copy) { MaxHeight = 240 };
        Draw(warning, BrandMode.Light, "real-confirm-small");
        SetupNoticeWindow again = new() { MaxHeight = 320 };
        again.AExact.IsExpanded = true;
        Looks.ShowOutOfSight(again);
        Assert.True(again.AScroll.ScrollableHeight > 0);                    // it really scrolls here
        Assert.Same(again.AHeading, Looks.Focused(again));                  // the keyboard starts on the question, so a first Enter agrees to nothing
        Assert.True(again.ASetUp.TransformToAncestor(again).TransformBounds(new Rect(again.ASetUp.RenderSize)).Bottom <= again.RenderSize.Height);   // the buttons are not scrolled away
        again.Close();
    });

    [Fact]
    public void TheRealWindowsAlsoDrawAtTheLargestText() => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(BrandMode.Light);
        Draw(new SetupNoticeWindow(), BrandMode.Light, "real-setup-notice-225", 225);
        ConfirmWindow open = new(ConfirmCopy.RemoveApp(UninstallKind.Package));
        open.AMore.IsExpanded = true;
        Draw(open, BrandMode.Light, "real-confirm-225", 225);
    });
}
