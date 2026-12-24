// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// What a picture of a real window must show, read from its pixels and the drawn tree, so a blank, black or unstyled drawing fails: shared by the
/// dialog, main window and other picture tests.
/// </summary>
internal static class PictureChecks
{
    /// <summary>The least contrast the smallest text may have against what is behind it (WCAG's 4.5 to 1).</summary>
    internal const double LeastContrast = 4.5;

    internal static Rect Bounds(Window w, FrameworkElement e) => e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));

    internal static string Describe(FrameworkElement e) => e is TextBlock t ? "\"" + t.AllText()[..Math.Min(30, t.AllText().Length)] + "\"" : e.GetType().Name + " " + (e as ContentControl)?.Content;

    /// <summary>A window has one main button at most, in every state that is drawn.</summary>
    internal static void AssertOneMainButton(Window w, string name)
    {
        Assert.True(w.IsVisible, $"{name}: the window is not on show, so its buttons cannot be counted");
        IReadOnlyList<string> main = WindowRules.MainButtons(w);
        Assert.True(main.Count <= 1, $"{name}: {main.Count} main buttons: {string.Join(", ", main)}");
    }

    /// <summary>
    /// What the picture must show, read from its pixels and the drawn tree: every word that is on show is inside the window (or in a scroll area that scrolls), is drawn and, unless its control is off, has
    /// at least <see cref="LeastContrast"/> to 1 against what is behind it, and the buttons are whole and inside the window. The picture is one at 100%, and the window is
    /// left laid out for that, so a box read from it is the same box in the picture whatever the machine's own scale is.
    /// </summary>
    internal static void AssertDrawnAndLegible(Window w, BitmapSource picture, string name)
    {
        AssertOneMainButton(w, name);
        Assert.Equal(96, picture.DpiX, 3);   // a unit of the window is a pixel of the picture
        Looks.LayOutAt(w, 1);
        Looks.Pixels pixels = new(picture);
        Size client = Looks.ClientSize(w);   // the window inside its frame, which is what the picture shows
        Rect window = new(0, 0, client.Width, client.Height);
        Assert.True(picture.PixelWidth >= (int)Math.Floor(window.Width) && picture.PixelHeight >= (int)Math.Floor(window.Height), $"{name}: the picture is smaller than the window");
        int measured = 0;
        foreach (FrameworkElement e in DrawnTree.Below(w).OfType<FrameworkElement>().Where(x => x.IsVisible && x.ActualWidth > 0 && x.ActualHeight > 0))
        {
            bool text = e is TextBlock t && t.AllText().Any(char.IsLetterOrDigit);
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
            if (!text || IsOff(w, e)) { continue; }   // text on a control that is off has no contrast to meet (WCAG 2.2, 1.4.3; BrandContrast's TextDisabled)
            double ratio = BestContrast(pixels, box);
            Assert.True(ratio >= LeastContrast, $"{name}: {Describe(e)} is drawn with contrast {ratio:0.0} to 1, below {LeastContrast}");
            measured++;
        }
        Assert.True(measured >= 2, $"{name}: only {measured} pieces of text could be measured");
    }

    /// <summary>
    /// Whether <paramref name="e"/> belongs to a control that is off: it is not enabled, or it is a label the window greys with its box
    /// (drawn in <c>Brand.TextDisabled</c>, as a box's unit is while the box is off).
    /// </summary>
    private static bool IsOff(Window w, FrameworkElement e) =>
        !e.IsEnabled
        || (e is TextBlock t && t.Foreground is SolidColorBrush drawn && w.TryFindResource("Brand.TextDisabled") is SolidColorBrush off && drawn.Color == off.Color);

    /// <summary>The strongest contrast between any pixel in the box and the colour most of the box is: where text is drawn, that is the text against its background.</summary>
    internal static double BestContrast(Looks.Pixels pixels, Rect box)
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
}
