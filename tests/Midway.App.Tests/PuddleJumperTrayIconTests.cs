// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Midway.Core;
using PjTray = PuddleJumper.App.TrayIconImage;

namespace Midway.App.Tests;

/// <summary>Puddle Jumper's tray icon: its own icon with a health dot whose colour follows the level (issue #170).</summary>
public sealed class PuddleJumperTrayIconTests
{
    private static Color PixelAt(BitmapSource image, int x, int y)
    {
        byte[] bgra = new byte[4];
        image.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), bgra, 4, 0);
        return Color.FromRgb(bgra[2], bgra[1], bgra[0]);
    }

    [Theory]
    [InlineData(SummaryLevel.Good)]
    [InlineData(SummaryLevel.Paused)]
    [InlineData(SummaryLevel.Warning)]
    [InlineData(SummaryLevel.Problem)]
    public void TheDotIsTheLevelsColourAtTheBottomRight(SummaryLevel level) => Sta.Run(() =>
    {
        BitmapSource image = PjTray.Render(level);
        Assert.Equal(32, image.PixelWidth);
        Assert.Equal(32, image.PixelHeight);
        Assert.True(image.IsFrozen);
        Assert.Equal(PjTray.DotColour(level), PixelAt(image, 23, 23));
    });

    [Fact]
    public void TheTrayGetsAWholeWindowsIconOfTheSameSize() => Sta.Run(() =>
    {
        using System.Drawing.Icon icon = PjTray.RenderIcon(SummaryLevel.Good);   // not a RenderTargetBitmap or an image with no address: the tray library crashed the app on both
        Assert.Equal(32, icon.Width);
        Assert.Equal(32, icon.Height);
    });

    [Fact]
    public void EveryLevelHasItsOwnColourSoTheStatesCanBeTold() => Sta.Run(() =>
    {
        Color[] colours = Enum.GetValues<SummaryLevel>().Select(PjTray.DotColour).ToArray();
        Assert.Equal(colours.Length, colours.Distinct().Count());
    });

    [Fact]
    public void TheDotHasAWhiteRingAndTheRestIsTheIcon() => Sta.Run(() =>
    {
        BitmapSource image = PjTray.Render(SummaryLevel.Good);
        Assert.Equal(Colors.White, PixelAt(image, 23, 30));                // the ring, between the dot and the corner
        Assert.NotEqual(PixelAt(PjTray.Render(SummaryLevel.Good), 4, 4), PjTray.DotColour(SummaryLevel.Good));
    });
}
