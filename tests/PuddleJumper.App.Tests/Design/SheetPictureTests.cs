// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests.Design;

/// <summary>The sheets the gallery pictures are drawn on.</summary>
public sealed class SheetPictureTests
{
    /// <summary>
    /// A sheet's one-unit lines are solid at the picture's own scale (#209): laid out for the machine's scale, they were split over two pixels. On any one
    /// machine only a case at another scale than the screen's fails without the fix.
    /// </summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void ASheetsLinesAreWholePixels(double scale) => Sta.Run(() =>
    {
        StackPanel rows = new() { Width = 40, Background = Brushes.White };
        for (int i = 0; i < 12; i++) { _ = rows.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 7, 0, 0), Background = Brushes.Black }); }
        BitmapSource picture = Scenes.Picture(rows, BrandMode.Light, margin: 0, scale: scale);
        int stride = picture.PixelWidth * 4;
        byte[] pixels = new byte[stride * picture.PixelHeight];
        picture.CopyPixels(pixels, stride, 0);
        Assert.All(Enumerable.Range(0, picture.PixelHeight), y => Assert.Contains(pixels[(y * stride) + (picture.PixelWidth * 2) + 2], new byte[] { 0, 255 }));
    });
}
