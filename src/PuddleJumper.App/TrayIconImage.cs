// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Midway.Core;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's tray icon: its own icon with a small health dot at the bottom right, drawn here so there is one
/// icon file and four states. The dot has a white ring so it can be told from the icon on a dark or a light taskbar,
/// and its colour is never the only signal: the tooltip says the same in words.
/// </summary>
internal static class TrayIconImage
{
    private const int Size = 32;

    private const string IconResource = "PuddleJumper.icon-32.png";   // embedded: no pack: address, so it loads with or without an Application

    /// <summary>The colour of the dot for a level.</summary>
    internal static Color DotColour(SummaryLevel level) => level switch
    {
        SummaryLevel.Good => Color.FromRgb(0x2E, 0x9E, 0x5B),
        SummaryLevel.Warning => Color.FromRgb(0xE0, 0x9A, 0x10),
        SummaryLevel.Problem => Color.FromRgb(0xD0, 0x3B, 0x3B),
        _ => Color.FromRgb(0x8A, 0x8A, 0x8A),
    };

    /// <summary>The icon with the dot for a level, as a frozen 32 by 32 picture.</summary>
    internal static BitmapSource Render(SummaryLevel level)
    {
        using Stream png = typeof(TrayIconImage).Assembly.GetManifestResourceStream(IconResource)
            ?? throw new InvalidOperationException("The tray icon is missing from the app.");
        BitmapImage icon = new();
        icon.BeginInit();
        icon.StreamSource = png;
        icon.CacheOption = BitmapCacheOption.OnLoad;
        icon.EndInit();
        icon.Freeze();

        DrawingVisual visual = new();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawImage(icon, new Rect(0, 0, Size, Size));
            Point centre = new(Size - 9, Size - 9);
            dc.DrawEllipse(Brushes.White, null, centre, 9, 9);
            dc.DrawEllipse(new SolidColorBrush(DotColour(level)), null, centre, 6.5, 6.5);
        }
        RenderTargetBitmap target = new(Size, Size, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        // The tray library takes a loaded image, not a bitmap drawn in memory: round-trip it through PNG.
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using MemoryStream stream = new();
        encoder.Save(stream);
        stream.Position = 0;
        BitmapImage image = new();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
