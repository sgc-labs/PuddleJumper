// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The design gallery: every component, and the real windows and the real tray menu, drawn in light, dark and high contrast, at
/// 100% and, when pictures are written, at 150%. With <c>PJ_DESIGN_OUT</c> set to a folder the pictures are written there as PNGs (docs\design\ holds
/// the kept ones); otherwise the tests only check that every picture draws. The mock-ups stay as the tests' record of what each window says
/// (<see cref="RealMainPicturesTests"/>), but no picture is drawn from them: every window in a picture is the real one. The gallery is a test, never part of the app.
/// </summary>
public sealed class DesignGalleryTests
{
    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    [Theory]
    [MemberData(nameof(Modes))]
    public void EveryComponentDraws(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);   // the mark is drawn in one colour there, as in the app
        foreach (double scale in Scenes.Scales)
        {
            System.Windows.Media.Imaging.BitmapSource picture = Scenes.Picture(Scenes.Host(mode, new ComponentsSheet()), mode, scale: scale);
            Assert.True(picture.PixelWidth > 100 && picture.PixelHeight > 100, "components");
            if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Combine(folder, $"components-{Scenes.Slug(mode)}{Scenes.At(scale)}.png")); }
        }
    });

    /// <summary>The real main window in every state, three across.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void TheMainWindowDrawsInEveryState(BrandMode mode) => Sta.Run(() => Scenes.Sheet(mode, "main-states", scale => MainWindowCells(mode, scale)));

    private static IEnumerable<Border> MainWindowCells(BrandMode mode, double scale)
    {
        foreach (MainMockState state in MainMockState.All)
        {
            MainWindow w = RealMainPicturesTests.Shown(state, mode);
            System.Windows.Media.Imaging.RenderTargetBitmap shot = Scenes.LaptopShot(w, scale)!;
            w.Close();
            yield return Scenes.Cell(mode, "Puddle Jumper", shot, hideTitle: true);
        }
    }

    /// <summary>The real Settings with every note closed, and with them open.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void SettingsDrawsWithItsNotesClosedAndOpen(BrandMode mode) => Sta.Run(() => Scenes.Sheet(mode, "settings", scale => SettingsCells(mode, scale), width: 1060));

    private static IEnumerable<Border> SettingsCells(BrandMode mode, double scale)
    {
        foreach (bool open in new[] { false, true })
        {
            SettingsWindow w = RealSettingsPicturesTests.Shown(mode, open, problem: false);
            System.Windows.Media.Imaging.RenderTargetBitmap shot = Scenes.LaptopShot(w, scale)!;
            w.Close();
            yield return Scenes.Cell(mode, w.Title, shot, hideTitle: false);
        }
    }

    /// <summary>The same two windows scrolled to their end: what a laptop screen hides below the fold.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void SettingsDrawsScrolledToItsEnd(BrandMode mode) => Sta.Run(() => Scenes.Sheet(mode, "settings-bottom", scale => SettingsBottomCells(mode, scale), width: 1060));

    private static IEnumerable<Border> SettingsBottomCells(BrandMode mode, double scale)
    {
        foreach (bool open in new[] { false, true })
        {
            SettingsWindow w = RealSettingsPicturesTests.Shown(mode, open, problem: false);
            System.Windows.Media.Imaging.RenderTargetBitmap? shot = Scenes.LaptopShot(w, scale, bottom: true);
            string title = w.Title;
            w.Close();
            if (shot is not null) { yield return Scenes.Cell(mode, title, shot, hideTitle: false); }
        }
    }

    /// <summary>The tray menu the app builds (<see cref="ShellTrayIcon"/>), for each thing a state offers: set up, start, pause, continue, switch on.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void TheTrayMenuDraws(BrandMode mode) => Sta.Run(() => Scenes.Sheet(mode, "tray", scale => TrayCells(mode, scale), width: 1060));

    private static readonly (SnowflakeSummary Summary, ControlAction Action, bool SharingOn)[] TrayStates =
    [
        (SnowflakeSummary.NotSetUp, ControlAction.SetUp, false),
        (SnowflakeSummary.NeedsAdministrator, ControlAction.None, false),
        (SnowflakeSummary.Of(null), ControlAction.Start, false),
        (SnowflakeSummary.Of(null), ControlAction.Pause, true),   // sharing: Close says it stays on
        (SnowflakeSummary.Of(null), ControlAction.Continue, false),
        (SnowflakeSummary.Of(null), ControlAction.SwitchOn, false),
    ];

    private static IEnumerable<Border> TrayCells(BrandMode mode, double scale)
    {
        foreach ((SnowflakeSummary summary, ControlAction action, bool sharingOn) in TrayStates)
        {
            IReadOnlyList<TrayMenuItem> items = TrayModel.Of(summary, action, sharingOn).Menu;
            System.Windows.Media.Imaging.RenderTargetBitmap shot = TrayMenuShot(mode, items, scale);
            System.Windows.Controls.Image picture = new() { Source = shot, Stretch = System.Windows.Media.Stretch.None, SnapsToDevicePixels = true, Margin = new Thickness(0, 0, 28, 28), VerticalAlignment = VerticalAlignment.Top };
            yield return new Border { Child = picture, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        }
    }

    /// <summary>The real tray menu with <paramref name="items"/>, laid out where it stands (not opened as a popup on the screen), in one set and at one scale.</summary>
    private static System.Windows.Media.Imaging.RenderTargetBitmap TrayMenuShot(BrandMode mode, IReadOnlyList<TrayMenuItem> items, double scale)
    {
        using IDisposable theme = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        using ShellTrayIcon icon = new();
        icon.SetMenu(items, _ => { });
        ContextMenu menu = icon.Menu!;
        BrandTheme.Use(menu, mode);
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, System.Windows.Media.Color colour) in Scenes.HighContrastBlack) { menu.Resources[key] = colour; }
        }
        menu.UseLayoutRounding = true;
        _ = menu.ApplyTemplate();
        menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        menu.Arrange(new Rect(menu.DesiredSize));
        menu.UpdateLayout();
        Assert.Equal(items.Count, menu.Items.OfType<MenuItem>().Count());
        Assert.True(menu.ActualWidth > 100 && menu.ActualHeight > 30 * items.Count, $"the menu is not laid out ({menu.ActualWidth}x{menu.ActualHeight})");
        System.Windows.Media.Imaging.RenderTargetBitmap shot = new((int)Math.Floor(menu.ActualWidth * scale), (int)Math.Floor(menu.ActualHeight * scale), 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        shot.Render(menu);
        shot.Freeze();
        return shot;
    }

    private static readonly double[] MarkSizes = [36.0, 96.0];

    [Fact]
    public void TheMarkInEveryScenesHeaderAndBannerIsTheOneBlueRingAndTheCraft() => Sta.Run(() =>
    {
        // the gallery's pictures show the mark as the app draws it: a ring in the one blue, and a craft whose only orange is its engine glow
        foreach (double size in MarkSizes)
        {
            var root = Assert.IsType<Canvas>(Scenes.Mark(size).Child);
            Assert.Equal(7, root.Children.Count);                                   // tile, sky, rim, surface, glow, ring, craft
            var ring = Assert.IsType<System.Windows.Shapes.Path>(root.Children[5]);
            Assert.Equal(PuddleJumperMark.Hex("#338CED"), Assert.IsType<System.Windows.Media.SolidColorBrush>(ring.Stroke).Color);
            Assert.Equal(PuddleJumperMark.Hex("#338CED"), Assert.IsType<System.Windows.Media.SolidColorBrush>(((System.Windows.Shapes.Path)root.Children[3]).Fill).Color);
            Assert.Single(PuddleJumperMark.ShipParts, part => part.Colour == "#E76624");
            Assert.Equal("#E76624", PuddleJumperMark.ShipParts[0].Colour);          // the engine glow
        }
    });
}
