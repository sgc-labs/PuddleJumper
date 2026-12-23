// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
extern alias setup;
using System.IO;
using System.Windows;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSetup = setup::PuddleJumper.Setup;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Where About opens: centred on the window that opened it and wholly on that window's screen, or where it was last left.
/// These windows are on the real screen, not a made-up one (ScrollAccess.UseWorkArea): WPF centres an owned window on its owner and then keeps it inside the usable area of the
/// real screen nearest the owner, so a made-up area changes nothing, and an owner placed far off every screen would pull About onto the real one. They run on the hidden
/// desktop that window tests run on, where nobody sees them.
/// </summary>
[Collection("TextScale")]
public sealed class PjWindowPlaceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "pj-places-" + Guid.NewGuid().ToString("N"));

    private string PlacesFile => Path.Combine(_folder, "windows.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) { Directory.Delete(_folder, recursive: true); }
    }

    /// <summary>The window About is opened from.</summary>
    private static Window OwnerAt(double left, double top)
    {
        Window owner = new()
        {
            Width = 512,   // the main window's designed size
            Height = 580,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = left,
            Top = top,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        owner.Show();
        owner.UpdateLayout();
        return owner;
    }

    private static Window OwnerInTheMiddle() => OwnerAt(Main.Left + ((Main.Width - 512) / 2), Main.Top + ((Main.Height - 580) / 2));

    private static Rect Main => SystemParameters.WorkArea;

    private static PjAbout OpenAbout(Window owner)
    {
        PjAbout about = new(_ => null, Path.GetTempPath(), () => true) { Owner = owner, ShowActivated = false };
        about.Show();
        about.UpdateLayout();
        return about;
    }

    private static void AssertWhollyOn(Rect screen, Window w)
    {
        Rect seen = SeenFrame.Of(w);
        Assert.True(seen.Left >= screen.Left - 1 && seen.Right <= screen.Right + 1, $"across: {seen.Left} to {seen.Right}, on a screen from {screen.Left} to {screen.Right}");
        Assert.True(seen.Top >= screen.Top - 1 && seen.Bottom <= screen.Bottom + 1, $"down: {seen.Top} to {seen.Bottom}, on a screen from {screen.Top} to {screen.Bottom}");
    }

    private static void AssertCentredAcross(Window owner, Window w) => Assert.Equal(owner.Left + (owner.ActualWidth / 2), w.Left + (w.ActualWidth / 2), 2.0);

    private static void AssertCentredOn(Window owner, Window w)
    {
        AssertCentredAcross(owner, w);
        Assert.Equal(owner.Top + (owner.ActualHeight / 2), w.Top + (w.ActualHeight / 2), 2.0);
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

    [Fact]
    public void OnlyMainSettingsAndAboutAreRemembered() => Sta.Run(() =>
    {
        Assert.Equal("main", Placement.GetRemembers(new PjMain()));
        Assert.Equal("about", Placement.GetRemembers(new PjAbout(_ => null, Path.GetTempPath(), () => true)));
        string[] remembered = [.. Directory.GetFiles(Repo.File("src/PuddleJumper.App"), "*Window.xaml")
            .Where(f => File.ReadAllText(f).Contains("Placement.Remembers=", StringComparison.Ordinal)).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];
        Assert.Equal(["AboutWindow.xaml", "MainWindow.xaml", "SettingsWindow.xaml"], remembered);
    });

    [Fact]
    public void SetupDeletesWindowPlacesUnderTheAppsName() => Assert.Equal(SupportReportFile.AppName, PjSetup.SetupWording.Facts.WindowPlacesApp);
}

/// <summary>Why a test that puts a window on the real screen is skipped, or null when it can run.</summary>
internal static class UnseenRealScreen
{
    internal static string? WhyNot(int screens) =>
        !HiddenDesktop.Wanted ? "puts windows on the real screen, so it runs only on the hidden desktop"
        : ScreenLimits.Emulating ? "asks where Windows puts a window on the real screen; the runner's small screen is emulated in this run"
        : screens > 1 && SystemParameters.VirtualScreenWidth <= SystemParameters.PrimaryScreenWidth ? "needs a second screen beside the main one"
        : null;
}

/// <summary>A test with windows on the real screen, where nobody sees them.</summary>
internal sealed class UnseenRealScreenFactAttribute : FactAttribute
{
    public UnseenRealScreenFactAttribute(int screens = 1)
    {
        Screens = screens;
        Skip = UnseenRealScreen.WhyNot(screens);
    }

    /// <summary>How many screens, side by side, it needs.</summary>
    public int Screens { get; }
}

/// <summary>The same for a theory.</summary>
internal sealed class UnseenRealScreenTheoryAttribute : TheoryAttribute
{
    public UnseenRealScreenTheoryAttribute() => Skip = UnseenRealScreen.WhyNot(1);
}
