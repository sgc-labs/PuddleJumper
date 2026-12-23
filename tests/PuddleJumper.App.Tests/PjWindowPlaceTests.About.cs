// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class PjWindowPlaceTests
{
    private static PjAbout OpenAbout(Window owner)
    {
        PjAbout about = new(_ => null, Path.GetTempPath(), () => true) { Owner = owner, ShowActivated = false };
        about.Show();
        about.UpdateLayout();
        return about;
    }

    [UnseenRealScreenTheory]
    [InlineData(100)]
    [InlineData(225)]
    public void AboutOpensCentredOnItsOwnerAndOnScreen(int percent) => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(percent);
        Window owner = OwnerInTheMiddle();
        PjAbout about = OpenAbout(owner);
        AssertWhollyOn(Main, about);
        AssertCentredAcross(owner, about);
        if (percent == 100) { AssertCentredOn(owner, about); }   // at 225% it can be nearly as tall as the screen, which then decides how high it is
        owner.Close();
    });

    [UnseenRealScreenTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AboutFromAPartlyOffScreenOwnerIsPulledOn(bool right, bool bottom) => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(225);
        Window owner = OwnerAt(right ? Main.Right - 250 : Main.Left - 230, bottom ? Main.Bottom - 300 : Main.Top);   // most of it stays on this screen, so this is its screen on a PC with two
        PjAbout about = OpenAbout(owner);
        AssertWhollyOn(ScrollAccess.OnScreenWorkArea(owner)!.Value, about);
        owner.Close();
    });

    [UnseenRealScreenFact]
    public void OpenedTwiceAboutComesUpAtTheSamePlaceFromTheWindowThatOpenedIt() => Sta.Run(() =>
    {
        Window owner = OwnerInTheMiddle();
        PjAbout first = OpenAbout(owner);
        Vector from = new(first.Left - owner.Left, first.Top - owner.Top);
        first.Close();
        owner.Left += 60;
        PjAbout second = OpenAbout(owner);
        Assert.Equal(from.X, second.Left - owner.Left, 1.5);
        Assert.Equal(from.Y, second.Top - owner.Top, 1.5);
        owner.Close();
    });

    [UnseenRealScreenFact(2)]
    public void OnASecondScreenAboutOpensOnThatScreenToo() => Sta.Run(() =>
    {
        bool toTheLeft = SystemParameters.VirtualScreenLeft < 0;
        Window owner = OwnerAt(toTheLeft ? -700 : SystemParameters.PrimaryScreenWidth + 200, Main.Top + 100);
        Rect screen = ScrollAccess.OnScreenWorkArea(owner)!.Value;
        Assert.NotEqual(Main, screen);
        AssertWhollyOn(screen, OpenAbout(owner));
        owner.Close();
    });

    [UnseenRealScreenFact]
    public void AboutReopensWhereLeftUnlessItsScreenIsGone() => Sta.Run(() =>
    {
        Window owner = OwnerInTheMiddle();
        Placement.PixelRect screen = new(-100_000, -100_000, 100_000, 100_000);
        using (Placement.UseFile(PlacesFile, _ => screen))
        {
            PjAbout first = OpenAbout(owner);
            AssertCentredOn(owner, first);
            (first.Left, first.Top) = (Main.Left + 30, Main.Top + 20);
            first.Close();
        }
        using (Placement.UseFile(PlacesFile, _ => screen))   // the app was started again: the place comes from the file
        {
            PjAbout again = OpenAbout(owner);
            Assert.Equal(Main.Left + 30, again.Left, 1.0);
            Assert.Equal(Main.Top + 20, again.Top, 1.0);
            again.Close();
        }
        using (Placement.UseFile(PlacesFile, _ => null)) { AssertCentredOn(owner, OpenAbout(owner)); }
        owner.Close();
    });
}
