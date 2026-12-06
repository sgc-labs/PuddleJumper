// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The design gallery (issue sgc-labs/sgc-shared#4): every component, and mock-ups of the new windows assembled from them with the new copy, drawn in light, dark and
/// high contrast. With <c>PJ_DESIGN_OUT</c> set to a folder the pictures are written there as PNGs (docs\design\ holds the kept ones); otherwise the
/// tests only check that every picture draws. The gallery is a test, never part of the app.
/// </summary>
public sealed class DesignGalleryTests
{
    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    private static void Emit(FrameworkElement root, BrandMode mode, string name, double scale = 1)
    {
        System.Windows.Media.Imaging.BitmapSource picture = Scenes.Picture(root, mode, scale: scale);
        Assert.True(picture.PixelWidth > 100 && picture.PixelHeight > 100, name);
        if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Combine(folder, $"{name}-{Scenes.Slug(mode)}.png")); }
    }

    private static Border Cell(Border framed)
    {
        framed.Margin = new Thickness(0, 0, 28, 28);
        framed.VerticalAlignment = VerticalAlignment.Top;
        framed.HorizontalAlignment = HorizontalAlignment.Left;
        return framed;
    }

    private static WrapPanel Sheet(double width) => new() { Width = width, Orientation = Orientation.Horizontal };

    /// <summary>The six states of the main window in one picture, three across.</summary>
    internal static FrameworkElement MainStates(BrandMode mode)
    {
        WrapPanel grid = Sheet(1590);
        foreach (MainMockState state in MainMockState.All)
        {
            _ = grid.Children.Add(Cell(Scenes.Framed(mode, "Puddle Jumper", new MainMock(state), hideTitle: true)));
        }
        return Scenes.Host(mode, grid);
    }

    /// <summary>Settings with every note closed, and with them open.</summary>
    internal static FrameworkElement Settings(BrandMode mode)
    {
        WrapPanel grid = Sheet(1060);
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, "Puddle Jumper settings", new SettingsMock())));
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, "Puddle Jumper settings", new SettingsMock(notesOpen: true))));
        return Scenes.Host(mode, grid);
    }

    /// <summary>The setup notice (closed and open), About, the removal question and the progress window in its three stages.</summary>
    internal static FrameworkElement Dialogs(BrandMode mode)
    {
        WrapPanel grid = Sheet(1590);
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, SetupNotice.WindowTitle, new SetupNoticeMock(), hideTitle: true)));
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, SetupNotice.WindowTitle, new SetupNoticeMock(exactOpen: true), hideTitle: true)));
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, "About Puddle Jumper", new AboutMock(), hideTitle: true)));
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, "Puddle Jumper", new ConfirmMock())));
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, "Puddle Jumper", new ProgressMock(ProgressStage.Working))));
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, "Puddle Jumper: Done", new ProgressMock(ProgressStage.Done))));
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, "Puddle Jumper: It did not finish", new ProgressMock(ProgressStage.Failed))));
        _ = grid.Children.Add(Cell(Scenes.Framed(mode, "About Puddle Jumper", new AboutMock(smallPrintOpen: true), hideTitle: true)));
        return Scenes.Host(mode, grid);
    }

    /// <summary>The tray's menu, tooltip and note.</summary>
    internal static FrameworkElement Tray(BrandMode mode) => Scenes.Host(mode, new TrayMock(), new Thickness(0));

    [Theory]
    [MemberData(nameof(Modes))]
    public void EveryComponentDraws(BrandMode mode) => Sta.Run(() => Emit(Scenes.Host(mode, new ComponentsSheet()), mode, "components"));

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheMainWindowDrawsInEveryState(BrandMode mode) => Sta.Run(() => Emit(MainStates(mode), mode, "main-states"));

    [Theory]
    [MemberData(nameof(Modes))]
    public void SettingsDrawsWithItsNotesClosedAndOpen(BrandMode mode) => Sta.Run(() => Emit(Settings(mode), mode, "settings"));

    [Theory]
    [MemberData(nameof(Modes))]
    public void EveryOtherWindowDraws(BrandMode mode) => Sta.Run(() => Emit(Dialogs(mode), mode, "mock-dialogs"));   // the kept dialogs-*.png are drawn from the real windows (RealAboutProgressTests)

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheTrayMenuDraws(BrandMode mode) => Sta.Run(() => Emit(Tray(mode), mode, "tray"));

    private static readonly double[] MarkSizes = [36.0, 96.0];

    [Fact]
    public void TheMarkInEveryScenesHeaderAndBannerIsTheOneBlueRingAndTheCraft() => Sta.Run(() =>
    {
        // issue #80: the gallery's pictures show the mark as the app draws it: a ring in the one blue, and a craft whose only orange is its engine glow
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
