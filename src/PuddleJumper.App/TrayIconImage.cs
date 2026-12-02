// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Runtime.InteropServices;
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
        target.Freeze();
        return target;
    }

    /// <summary>
    /// The same picture as a Windows icon. The tray library cannot take a bitmap drawn in memory (it crashed the app
    /// at start), nor one with no file address, so the icon is handed over whole. It owns its handle; make four, once.
    /// </summary>
    internal static System.Drawing.Icon RenderIcon(SummaryLevel level)
    {
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(Render(level)));
        using MemoryStream stream = new();
        encoder.Save(stream);
        stream.Position = 0;
        using System.Drawing.Bitmap bitmap = new(stream);
        IntPtr handle = bitmap.GetHicon();
        try
        {
            using System.Drawing.Icon borrowed = System.Drawing.Icon.FromHandle(handle);
            return (System.Drawing.Icon)borrowed.Clone();   // a copy that owns its own handle, so the one above can go
        }
        finally
        {
            _ = NativeMethods.DestroyIcon(handle);
        }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr handle);
    }
}