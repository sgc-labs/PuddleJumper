// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
extern alias setup;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Setup;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjSetup = setup::PuddleJumper.Setup;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The pictures of the setup window before a first install, with **Options** closed and open, in Puddle Jumper's own words. With <c>PJ_DESIGN_OUT</c> set they are written
/// as <c>setup-options-closed-*.png</c> and <c>setup-options-open-*.png</c>, at 100% and 150%, in the three colour sets; open also
/// at the biggest text (<c>setup-options-open-225-*.png</c>) and with the privacy page's address, shown when no browser opens (<c>setup-options-address-*.png</c>).
/// </summary>
public sealed class SetupOptionsPicturesTests
{
    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheFirstPageWithOptionsClosedAndOpenIsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        SetupWindow w = new(PjSetup.SetupWording.Facts);
        try
        {
            if (mode == BrandMode.HighContrast)
            {
                foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
            }
            w.Offer([true, true]);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, PjSetup.SetupWording.Words, 0));
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Save(w, "setup-options-closed", mode);

            Expander options = Assert.IsAssignableFrom<Expander>(w.FindName("AOptions"));
            Assert.Equal(Visibility.Visible, options.Visibility);
            options.IsExpanded = true;
            Looks.Settle(w);
            Save(w, "setup-options-open", mode);

            w.ShowPrivacyAddress();
            Looks.Settle(w);
            Save(w, "setup-options-address", mode);
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Fact]
    public void TheFirstPageWithOptionsOpenIsDrawnAtTheBiggestText() => Sta.Run(() =>
    {
        using IDisposable brand = BrandTheme.Force(BrandMode.Light);
        using IDisposable size = TextScale.Force(225);
        SetupWindow w = new(PjSetup.SetupWording.Facts);
        try
        {
            w.Offer([true, true]);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, PjSetup.SetupWording.Words, 0));
            Looks.ShowOutOfSight(w);
            Assert.IsAssignableFrom<Expander>(w.FindName("AOptions")).IsExpanded = true;
            Looks.Settle(w);
            Save(w, "setup-options-open-225", BrandMode.Light);
        }
        finally { w.MayClose = true; w.Close(); }
    });

    private static void Save(Window w, string name, BrandMode mode)
    {
        w.UpdateLayout();
        foreach (double scale in Scenes.Scales)
        {
            RenderTargetBitmap shot = Scenes.ShotOf(w, scale);
            Assert.True(shot.PixelWidth > 100 && shot.PixelHeight > 100, name);
            if (w.TryFindResource("Brand.HeaderRim") is not SolidColorBrush rim) { throw new InvalidOperationException($"{name}: the window has no rim colour for its edge."); }
            if (mode == BrandMode.HighContrast) { Assert.Equal(Colors.White, rim.Color); }   // the stand-in's white, so the black page does not run into the black behind it
            // the edge Windows draws round a window (left, right and bottom), which a picture of the client area lacks (sgc-labs/sgc-shared#178)
            if (Scenes.OutFolder is { } folder) { Scenes.Save(WindowEdge.Add(shot, rim.Color, scale), Path.Combine(folder, $"{name}-{Scenes.Slug(mode)}{Scenes.At(scale)}.png")); }
        }
    }
}
