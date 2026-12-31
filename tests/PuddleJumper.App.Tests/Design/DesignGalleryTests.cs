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
/// 100% and, when pictures are written, at 150%. With <c>PJ_DESIGN_OUT</c> set to a folder the pictures are written there as PNGs;
/// otherwise the tests only check that every picture draws. The mock-ups stay as the tests' record of what each window says
/// (<see cref="RealMainPicturesTests"/>), but no picture is drawn from them: every window in a picture is the real one. The gallery is a test, never part of the app.
/// </summary>
public sealed partial class DesignGalleryTests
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
            if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, System.IO.Path.Join(folder, $"components-{Scenes.Slug(mode)}{Scenes.At(scale)}.png")); }
        }
    });

    /// <summary>The tray menu the app builds (<see cref="PjTrayIcon"/>), and the card that shows while the pointer rests on the icon, for each thing a state offers: stop, start, nothing (the first start is in the window), put right.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void TheTrayMenuDraws(BrandMode mode) => Sta.Run(() => Scenes.Sheet(mode, "tray", scale => TrayCells(mode, scale), width: 1060));

    private static readonly SnowflakeReading Sharing = new() { State = ProxyState.Running, ClientsNow = 3, BrokerOk = true, DayConnections = 5, DayKB = 1_200_000, PeriodConnections = 41, PeriodKB = 4_600_000 };

    private static readonly (SnowflakeReading? Reading, SnowflakeSummary Summary, ControlAction Action)[] TrayStates =
    [
        (Sharing, SnowflakeSummary.Of(Sharing), ControlAction.Stop),   // sharing: Close says it stays on
        (Sharing with { State = ProxyState.PausedByUser }, SnowflakeSummary.Stopped(new StopFound(true)), ControlAction.Start),
        (Sharing with { BrokerOk = false }, SnowflakeSummary.Of(Sharing with { BrokerOk = false }), ControlAction.Stop),
        (null, SnowflakeSummary.ReadyToStart, ControlAction.Start),
        (null, SnowflakeSummary.SwitchedOff, ControlAction.PutRight),
        (null, SnowflakeSummary.Looking, ControlAction.None),
    ];

    private static IEnumerable<Border> TrayCells(BrandMode mode, double scale)
    {
        foreach ((SnowflakeReading? reading, SnowflakeSummary summary, ControlAction action) in TrayStates)
        {
            ProxyView view = new(reading, summary, action, ConnectionsScenes.Taken) { StartsInWindow = summary.IsFirstStart };
            TrayModel model = TrayModel.Of(view);
            (System.Windows.Media.Imaging.RenderTargetBitmap menu, System.Windows.Media.Imaging.RenderTargetBitmap card) = TrayShots(mode, model, scale);
            StackPanel both = new() { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (System.Windows.Media.Imaging.RenderTargetBitmap shot in new[] { menu, card })
            {
                _ = both.Children.Add(new System.Windows.Controls.Image { Source = shot, Stretch = System.Windows.Media.Stretch.None, SnapsToDevicePixels = true, Margin = new Thickness(0, 0, 28, 28), HorizontalAlignment = HorizontalAlignment.Left });
            }
            yield return new Border { Child = both, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        }
    }

    /// <summary>The real tray menu and the card for one state, laid out where they stand (not opened as popups on the screen), in one set and at one scale.</summary>
    private static (System.Windows.Media.Imaging.RenderTargetBitmap Menu, System.Windows.Media.Imaging.RenderTargetBitmap Card) TrayShots(BrandMode mode, TrayModel model, double scale)
    {
        using IDisposable theme = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        using PjTrayIcon icon = PjTrayIcon.Real();
        icon.SetState(model.State, model.Level, model.Today, model.TodayTitle, model.Reason);
        icon.SetMenu(model.Menu, _ => { });
        ContextMenu menu = icon.MenuNow();
        System.Windows.Media.Imaging.RenderTargetBitmap first = Shot(menu);
        Assert.Equal(model.Menu.Count, menu.Items.OfType<MenuItem>().Count());
        bool laidOut = menu.ActualWidth > 100 && menu.ActualHeight > 30.0 * model.Menu.Count;
        Assert.True(laidOut, $"the menu is not laid out ({menu.ActualWidth}x{menu.ActualHeight})");
        return (first, Shot(icon.CardNow()));

        System.Windows.Media.Imaging.RenderTargetBitmap Shot(Control part)
        {
            BrandTheme.Use(part, mode);
            if (mode == BrandMode.HighContrast)
            {
                foreach ((object key, System.Windows.Media.Color colour) in Scenes.HighContrastBlack) { part.Resources[key] = colour; }
            }
            part.UseLayoutRounding = true;
            _ = part.ApplyTemplate();
            part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            part.Arrange(new Rect(part.DesiredSize));
            part.UpdateLayout();
            int wide = (int)Math.Ceiling(part.ActualWidth * scale), high = (int)Math.Ceiling(part.ActualHeight * scale);
            System.Windows.Media.Imaging.RenderTargetBitmap shot = new(wide, high, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
            shot.Render(part);
            shot.Freeze();
            return shot;
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void EveryColourOnTheComponentsSheetIsAToken(BrandMode mode) => Sta.Run(() =>
    {
        ResourceDictionary tokens = BrandTheme.Tokens(mode);
        Assert.All(ComponentsSheet.Swatched, name => Assert.IsAssignableFrom<System.Windows.Media.Brush>(tokens["Brand." + name]));
    });

    [Fact]
    public void TheBannerOnTheComponentsSheetShowsTheWholeMark() => Sta.Run(() =>
    {
        ComponentsSheet sheet = new();
        double room = (double)sheet.FindResource("Brand.Size.Mark.About");
        Assert.Equal(room, Assert.IsType<MarkView>(sheet.ABanner.Mark).Width);
    });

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
