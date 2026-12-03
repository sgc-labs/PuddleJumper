// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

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

    private static void Draw(Window w, BrandMode mode, string name, int text = 100)
    {
        using IDisposable size = TextScale.Force(text);
        StandIn(w, mode);
        Looks.ShowOutOfSight(w);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        Assert.True(picture.PixelWidth > 100 && picture.PixelHeight > 100);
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
