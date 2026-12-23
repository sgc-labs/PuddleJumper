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
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class WindowLookTests
{
    private static PjAbout About() => new(_ => null, Path.GetTempPath(), () => true);

    [Fact]
    public void LongerSentencesGrowOrScrollWithCloseInView() => Sta.Run(() => PjLooks.Each(mode =>
    {
        PjAbout w = About();
        PjLooks.Dress(w, mode);
        PjAbout plain = About();
        PjLooks.Dress(plain, mode);
        Looks.ShowOutOfSight(plain);
        double before = plain.ActualHeight;
        plain.Close();
        Lengthen(w);
        Looks.ShowOutOfSight(w);
        Assert.True(w.ActualHeight > before || w.AScroll.ScrollableHeight > 0);   // it made room or it scrolls
        Assert.True(w.AClose.TransformToAncestor(w).TransformBounds(new Rect(w.AClose.RenderSize)).Bottom <= w.RenderSize.Height);
        w.Close();
    }));
}
