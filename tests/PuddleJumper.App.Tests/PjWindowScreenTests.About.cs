// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class PjWindowScreenTests
{
    [Theory]
    [InlineData(1920, 1032, 225)]   // what a virtual machine showed: About, 225% text, a part open, placed 82 units from the top
    [InlineData(1920, 1032, 100)]
    [InlineData(1024, 700, 225)]    // and a small screen
    [InlineData(1024, 700, 100)]
    [InlineData(1366, 728, 150)]
    public void AboutKeepsCloseOnScreenWhenItsAnswersOpen(double width, double height, int percent) => Sta.Run(() =>
    {
        Rect area = Screen(width, height);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        using IDisposable text = TextScale.Force(percent);
        PjAbout w = new(_ => null, System.IO.Path.GetTempPath(), () => true) { WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left + 200, Top = area.Top + 82, ShowActivated = false };
        w.Show();
        w.UpdateLayout();
        AssertOnScreen(w, area, w.AClose, "closed");
        double top = w.Top;
        double closedHeight = w.ActualHeight;

        w.ASafe.IsChecked = true;   // the person opens the answers: the window grows
        Assert.True(Sta.Until(() => w.ActualHeight > closedHeight + 20 || w.ActualHeight >= area.Height - 1), $"the window did not grow ({closedHeight} to {w.ActualHeight})");
        w.UpdateLayout();
        Assert.True(w.ActualHeight <= area.Height + 0.5, $"the window is {w.ActualHeight} tall on a screen {area.Height} tall");
        AssertOnScreen(w, area, w.AClose, "opened");
        if (top + (SeenFrame.Of(w).Bottom - w.Top) > area.Bottom + 0.5) { Assert.True(w.Top < top, "it grew past the bottom, so it was moved up"); }   // the case the virtual machine showed

        w.ASafe.IsChecked = false;   // and closes it again
        Assert.True(Sta.Until(() => w.ActualHeight < closedHeight + 20));
        AssertOnScreen(w, area, w.AClose, "closed again");
        w.Close();
    });

    [Fact]
    public void AboutAt225OnASmallScreenGrowsPastItAndIsMovedUp() => Sta.Run(() =>
    {
        Rect area = Screen(1920, 900);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        using IDisposable text = TextScale.Force(225);
        PjAbout w = new(_ => null, System.IO.Path.GetTempPath(), () => true) { WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left + 200, Top = area.Top + 82, ShowActivated = false };
        w.Show();
        w.UpdateLayout();
        double top = w.Top;
        w.ASafe.IsChecked = true;
        Assert.True(Sta.Until(() => w.Top < top - 1 || w.ActualHeight >= area.Height - 1), "the window was not moved up as it grew");
        w.UpdateLayout();
        Assert.True(w.ActualHeight > area.Height - top + area.Top - 1, "the test is only worth something if the opened window is taller than the room below it");
        AssertOnScreen(w, area, w.AClose, "opened");
        w.Close();
    });
}
