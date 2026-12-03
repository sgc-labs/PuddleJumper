// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The real Settings window, drawn as WPF draws it in the three colour sets (issue #230), to compare with the design's picture of it (<c>settings-*.png</c>). With
/// <c>PJ_DESIGN_OUT</c> set the pictures are written there; otherwise the tests only check that the real window draws, in every set, at a normal and the biggest text size.
/// </summary>
public sealed class RealSettingsPicturesTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static readonly bool[] OpenOrNot = [false, true];

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>The real window in a set, shown out of sight and as tall as it wants to be (the picture is the whole of it).</summary>
    internal static SettingsWindow Shown(BrandMode mode, bool notesOpen, bool problem)
    {
        using IDisposable theme = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        SettingsWindow w = new(Now, 0);
        w.MaxHeight = double.PositiveInfinity;
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack)
            {
                w.Resources[key] = colour;
            }
        }
        else
        {
            Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);
        }
        if (problem)
        {
            w.AProblem.Visibility = Visibility.Visible;
            w.AProblem.Text = "Choose between 1 and 200 people at once, or turn the limit off.";
        }
        Looks.ShowOutOfSight(w);
        if (notesOpen)
        {
            foreach (ToggleButton glyph in Looks.Walk(w).OfType<ToggleButton>().Where(t => t.Style == t.TryFindResource("Brand.Style.InfoGlyph"))) { glyph.IsChecked = true; }
            w.UpdateLayout();
        }
        return w;
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowDrawsClosedAndWithItsNotesOpen(BrandMode mode) => Sta.Run(() =>
    {
        foreach (bool open in OpenOrNot)
        {
            SettingsWindow w = Shown(mode, open, problem: false);
            BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
            Assert.True(picture.PixelWidth > 300 && picture.PixelHeight > 300);
            if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Combine(folder, $"real-settings-{(open ? "open" : "closed")}-{Scenes.Slug(mode)}.png")); }
            w.Close();
        }
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSettingsWindowDrawsItsProblemAboveTheFooter(BrandMode mode) => Sta.Run(() =>
    {
        SettingsWindow w = Shown(mode, notesOpen: false, problem: true);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Combine(folder, $"real-settings-problem-{Scenes.Slug(mode)}.png")); }
        w.Close();
    });

    [Fact]
    public void TheRealSettingsWindowAtTheBiggestTextDraws() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        SettingsWindow w = Shown(BrandMode.Light, notesOpen: false, problem: true);
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);   // the installed copy's second removal
        w.AStale.Visibility = Visibility.Visible;   // and a newer version, the busiest the window gets
        w.AStaleText.Text = SettingsWindow.NewerVersionIsInstalled;
        w.UpdateLayout();
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(BrandMode.Light));
        if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Combine(folder, "real-settings-225-light.png")); }
        w.Close();
    });
}
