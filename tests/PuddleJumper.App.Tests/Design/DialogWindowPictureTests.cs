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
/// The setup notice and the confirmation questions as the real windows draw them (not the mock-ups), so the pictures can be compared with
/// <c>docs/design/dialogs-*.png</c> (issue #24). Set <c>PJ_DESIGN_OUT</c> to a folder to write <c>real-setup-notice-*.png</c> and <c>real-confirm-*.png</c>; without it the
/// tests only check that the windows draw in every set, the high contrast one with Windows' own colours stood in.
/// </summary>
public sealed class DialogWindowPictureTests
{
    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>Gives a window built in a high contrast set the colours of "High contrast black", which a test cannot switch on for real.</summary>
    private static void StandIn(Window w, BrandMode mode)
    {
        if (mode != BrandMode.HighContrast)
        {
            Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);   // the Windows look the app wears, as the Settings pictures do
            return;
        }
        foreach ((object key, System.Windows.Media.Color colour) in Scenes.HighContrastBlack)
        {
            w.Resources[key] = colour;
        }
    }

    private static string FileName(string name) => System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    private static void Draw(Window w, BrandMode mode, string name, int text = 100)
    {
        using IDisposable size = TextScale.Force(text);
        StandIn(w, mode);
        Looks.ShowOutOfSight(w);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        PictureChecks.AssertDrawnAndLegible(w, picture, $"{name}-{Scenes.Slug(mode)}-{text}");
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Combine(folder, $"{name}-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
        w.Close();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSetupNoticeDrawsInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);   // before the window is made: its mark is drawn in one colour there
        Draw(new SetupNoticeWindow(), mode, "real-setup-notice");
        SetupNoticeWindow open = new();
        open.AExact.IsExpanded = true;
        Draw(open, mode, "real-setup-notice-open");
        Func<bool>? edition = RealPc.TestHomeEdition;   // Windows Home, which has no speed limit to speak of (issue #93)
        RealPc.TestHomeEdition = () => true;
        try
        {
            SetupNoticeWindow home = new();
            home.AExact.IsExpanded = true;
            Draw(home, mode, "real-setup-notice-home-open");
        }
        finally
        {
            RealPc.TestHomeEdition = edition;
        }
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealConfirmationsDrawInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(mode);
        Draw(new ConfirmWindow(PuddleJumper.App.MainWindow.AppName, ConfirmWords.RemoveSharing), mode, "real-confirm");
        ConfirmWindow open = new(PuddleJumper.App.MainWindow.AppName, ConfirmWords.RemoveApp(UninstallKind.Package));
        open.AMore.IsExpanded = true;
        Draw(open, mode, "real-confirm-remove-app-open");
        Draw(ConfirmWindow.Notice(PuddleJumper.App.MainWindow.AppName, AppUninstall.PressUninstall.Statement, AppUninstall.PressUninstall.Text, AppUninstall.PressUninstall.Fix), mode, "real-confirm-notice");
        Draw(ConfirmWindow.Notice(PuddleJumper.App.MainWindow.AppName, AppUninstall.CouldNotStart.Statement, AppUninstall.CouldNotStart.Text, AppUninstall.CouldNotStart.Fix), mode, "real-confirm-notice-fix");
        Draw(new ConfirmWindow(PuddleJumper.App.MainWindow.AppName, ConfirmWords.UpdateCountries("Update the list of countries")), mode, "real-confirm-countries");
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)   // and every question the app really asks, with its Learn more closed and then open
        {
            Draw(new ConfirmWindow(PuddleJumper.App.MainWindow.AppName, q.Copy), mode, "real-confirm-" + FileName(q.Name));
            ConfirmWindow all = new(PuddleJumper.App.MainWindow.AppName, q.Copy);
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
        ConfirmWindow warning = new(PuddleJumper.App.MainWindow.AppName, tor.Copy) { MaxHeight = 240 };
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
        ConfirmWindow open = new(PuddleJumper.App.MainWindow.AppName, ConfirmWords.RemoveApp(UninstallKind.Package));
        open.AMore.IsExpanded = true;
        Draw(open, BrandMode.Light, "real-confirm-225", 225);
    });
}
