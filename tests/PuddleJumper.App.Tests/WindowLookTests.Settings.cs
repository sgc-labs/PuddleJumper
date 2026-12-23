// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class WindowLookTests
{
    private static PjSettings Settings() => new(Now, 0);

    /// <summary>Buttons in the scrolling part: after scrolling to the end each is inside what the person sees, and drawn.</summary>
    private static void CheckReachedByScrolling(PjSettings w, string where, double scale, BrandMode theme, IEnumerable<Button> buttons)
    {
        Looks.LayOutAt(w, scale);
        w.AScroll.ScrollToEnd();
        w.UpdateLayout();
        Looks.Pixels px = new(Looks.Picture(w, scale, Design.Scenes.Backdrop(theme)));
        foreach (Button b in buttons)
        {
            Assert.True(b.IsVisible, where + ": " + b.Name + " is not there");
            Rect inScroll = b.TransformToAncestor(w.AScroll).TransformBounds(new Rect(b.RenderSize));
            Assert.True(inScroll.Top >= -0.5 && inScroll.Bottom <= w.AScroll.ViewportHeight + 0.5, where + ": " + b.Name + " is out of view at the end of the scroll (" + inScroll + " in " + w.AScroll.ViewportHeight + ")");
            Rect box = b.TransformToAncestor(w).TransformBounds(new Rect(b.RenderSize));
            Assert.True(px.NotBackground(Design.Scenes.Backdrop(theme), (int)(box.X * scale), (int)(box.Y * scale), (int)(box.Right * scale), (int)(box.Bottom * scale)) > 20, where + ": " + b.Name + " is not drawn");
        }
    }

    [Fact]
    public void SmallScreenSettingsScrollByKeyboardSaveInView() => Sta.Run(() => PjLooks.Each(mode =>
    {
        PjSettings w = Settings();
        PjLooks.Dress(w, mode);
        w.MaxHeight = 480;   // 1920x1080 at 200% is 516 units; this is the 1366x768 at 150%
        Looks.ShowOutOfSight(w);
        Assert.True(w.AScroll.ScrollableHeight > 0);   // it really does not fit: the scroll viewer is doing the work
        Assert.True(w.AScroll.IsTabStop && w.AScroll.Focusable);
        Assert.True(w.ASave.IsVisible && w.ASave.TransformToAncestor(w).TransformBounds(new Rect(w.ASave.RenderSize)).Bottom <= w.RenderSize.Height);
        w.Close();
    }));
}
