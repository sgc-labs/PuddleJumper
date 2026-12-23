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
public sealed partial class PjWindowScreenTests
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
}
