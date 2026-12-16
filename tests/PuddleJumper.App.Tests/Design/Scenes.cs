// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// What the gallery's pictures are made of: a surface that wears one of the three colour sets, a stand-in for Windows' high contrast colours (the
/// real theme cannot be switched on from a test), and a picture of an element as WPF draws it. Gallery only; nothing here is in the app.
/// </summary>
internal static class Scenes
{
    /// <summary>The colours Windows' "High contrast black" theme gives (what the system colour keys hold there).</summary>
    internal static readonly (object Key, Color Colour)[] HighContrastBlack = [.. Sgc.TestSupport.ContrastStandIn.HighContrastBlack.Select(e => (e.Key, e.Value))];   // the family's one table

    /// <summary>What shows behind a window in a picture (Windows' desktop): a mid tone in light, near black in dark, black in high contrast.</summary>
    internal static Color Backdrop(BrandMode mode) => mode switch
    {
        BrandMode.Light => Color.FromRgb(0xC7, 0xCF, 0xDA),
        BrandMode.Dark => Color.FromRgb(0x0A, 0x0C, 0x0F),
        _ => Colors.Black,
    };

    /// <summary>A mark as the app draws it, still, for the header.</summary>
    internal static MarkView Mark(double size = 36) => new()
    {
        Width = size,
        Height = size,
        Child = PuddleJumperMark.Create(still: true).Root,
        Stretch = Stretch.Uniform,
    };

    /// <summary>A surface wearing one set of tokens (and in high contrast, the stand-in's colours), holding <paramref name="content"/>.</summary>
    internal static Border Host(BrandMode mode, FrameworkElement content, Thickness? padding = null)
    {
        Border host = new() { Child = content, Padding = padding ?? new Thickness(0), UseLayoutRounding = true, SnapsToDevicePixels = true };
        host.Resources.MergedDictionaries.Add(BrandTheme.Tokens(mode));
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in HighContrastBlack) { host.Resources[key] = colour; }
        }
        return host;
    }

    /// <summary>A window's mock-up in its frame, wearing a set.</summary>
    internal static Border Framed(BrandMode mode, string title, FrameworkElement body, bool hideTitle = false, ResizeMode resize = ResizeMode.CanResize) => Host(mode, new MockFrame(title, body, hideTitle, resize));

    /// <summary>A picture of <paramref name="root"/> (laid out on its own) on a backdrop, with <paramref name="margin"/> of backdrop around it.</summary>
    internal static BitmapSource Picture(FrameworkElement root, BrandMode mode, double margin = 28, double scale = 1)
    {
        Grid sheet = new() { Background = new SolidColorBrush(Backdrop(mode)), UseLayoutRounding = true };
        root.Margin = new Thickness(margin);
        _ = sheet.Children.Add(root);
        // drawn in a window, off the screen, so its controls are loaded as in an app: a control the window never loads keeps its template's resting values
        // (a switch that is on kept its track clear: the template's Opacity="0" outranks the on state set while the template was built, BrandMotion.Go)
        // the sheet sits on a canvas, which gives it all the room it asks for: Windows keeps a window no taller than about the screen, so a sheet that was the
        // window's own content was cut at the screen's height
        Canvas room = new();
        _ = room.Children.Add(sheet);
        Window holder = new() { Content = room, Width = 200, Height = 200, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Left = -32000, Top = -32000 };
        try
        {
            holder.Show();
            holder.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);   // Loaded is raised at this priority
            sheet.UpdateLayout();
            if (sheet.ActualHeight < sheet.DesiredSize.Height - 0.5 || sheet.ActualWidth < sheet.DesiredSize.Width - 0.5)
            {
                throw new InvalidOperationException($"the picture's sheet was laid out at {sheet.ActualWidth}x{sheet.ActualHeight}, smaller than the {sheet.DesiredSize} it asks for: it would be cut");
            }
            return Looks.AtScale(holder, scale, () =>   // laid out for the picture's scale, not the machine's (#209)
            {
                RenderTargetBitmap bitmap = new((int)Math.Ceiling(sheet.ActualWidth * scale), (int)Math.Ceiling(sheet.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bitmap.Render(sheet);
                bitmap.Freeze();
                return bitmap;
            });
        }
        finally
        {
            holder.Content = null;
            holder.Close();
        }
    }

    /// <summary>Writes a picture as a PNG.</summary>
    internal static void Save(BitmapSource picture, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        BitmapSource indexed = Indexed(picture);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(indexed));
        using FileStream file = File.Create(path);
        encoder.Save(file);
    }

    /// <summary>
    /// The picture in 256 colours chosen from the picture itself (a window drawing has few more), each pixel to its nearest, with no dithering: a third
    /// of the size, and the same on screen. (No library for it: this is the whole of it.)
    /// </summary>
    private static BitmapSource Indexed(BitmapSource picture)
    {
        BitmapSource source = picture.Format == PixelFormats.Bgra32 || picture.Format == PixelFormats.Pbgra32 ? picture : new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0);
        int width = source.PixelWidth, height = source.PixelHeight, stride = width * 4;
        byte[] bgra = new byte[stride * height];
        source.CopyPixels(bgra, stride, 0);
        // 128 colours that cover the most pixels, exactly (so the surfaces and the brand colours are the design's own, not an average), and 128 averages of
        // the remaining colours in coarse buckets (so gradients and shadows keep their steps); every pixel then takes the nearest
        Dictionary<int, int> counts = [];
        for (int i = 0; i < width * height; i++)
        {
            int key = bgra[i * 4] | (bgra[(i * 4) + 1] << 8) | (bgra[(i * 4) + 2] << 16);
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        List<KeyValuePair<int, int>> byCount = [.. counts.OrderByDescending(p => p.Value)];
        List<System.Windows.Media.Color> chosen = [.. byCount.Take(128).Select(p => System.Windows.Media.Color.FromRgb((byte)(p.Key >> 16), (byte)(p.Key >> 8), (byte)p.Key))];
        Dictionary<int, (long R, long G, long B, long N)> buckets = [];
        foreach (KeyValuePair<int, int> p in byCount.Skip(128))
        {
            int b = p.Key & 0xFF, g = (p.Key >> 8) & 0xFF, r = (p.Key >> 16) & 0xFF;
            int bucket = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
            (long R, long G, long B, long N) sum = buckets.GetValueOrDefault(bucket);
            buckets[bucket] = (sum.R + ((long)r * p.Value), sum.G + ((long)g * p.Value), sum.B + ((long)b * p.Value), sum.N + p.Value);
        }
        foreach ((long R, long G, long B, long N) sum in buckets.Values.OrderByDescending(v => v.N).Take(256 - chosen.Count))
        {
            chosen.Add(System.Windows.Media.Color.FromRgb((byte)(sum.R / sum.N), (byte)(sum.G / sum.N), (byte)(sum.B / sum.N)));
        }
        System.Windows.Media.Color[] colours = [.. chosen];
        BitmapPalette palette = new(colours);
        Dictionary<int, byte> nearest = [];
        byte[] indices = new byte[width * height];
        for (int i = 0; i < indices.Length; i++)
        {
            int key = bgra[i * 4] | (bgra[(i * 4) + 1] << 8) | (bgra[(i * 4) + 2] << 16);
            if (!nearest.TryGetValue(key, out byte index))
            {
                int best = int.MaxValue;
                for (int c = 0; c < colours.Length; c++)
                {
                    int db = bgra[i * 4] - colours[c].B, dg = bgra[(i * 4) + 1] - colours[c].G, dr = bgra[(i * 4) + 2] - colours[c].R;
                    int distance = (db * db) + (dg * dg) + (dr * dr);
                    if (distance < best) { best = distance; index = (byte)c; }
                }
                nearest[key] = index;
            }
            indices[i] = index;
        }
        return BitmapSource.Create(width, height, 96, 96, PixelFormats.Indexed8, palette, indices, width);
    }

    /// <summary>Where the pictures go when asked for (the environment variable <c>PJ_DESIGN_OUT</c>), or null: a normal test run writes nothing.</summary>
    internal static string? OutFolder => Environment.GetEnvironmentVariable("PJ_DESIGN_OUT") is { Length: > 0 } folder ? folder : null;

    /// <summary>The file name part of a mode.</summary>
    internal static string Slug(BrandMode mode) => mode switch { BrandMode.Light => "light", BrandMode.Dark => "dark", _ => "high-contrast" };

    /// <summary>
    /// The scales the pictures are drawn at (#121, DESIGN_SYSTEM §12): 100%, and when pictures are written also 150%, drawn again at 144 dpi rather than
    /// stretched, so text and hairlines are as Windows draws them at 150%. A normal test run draws 100% only.
    /// </summary>
    internal static double[] Scales => OutFolder is null ? [1.0] : [1.0, 1.5];

    /// <summary>What a picture's file name says of its scale: nothing at 100%, "-150" at 150%.</summary>
    internal static string At(double scale) => scale == 1.0 ? string.Empty : "-" + ((int)Math.Round(scale * 100)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes a real window's picture: <paramref name="at100"/> (drawn and checked by the caller) to <paramref name="path"/>, and the window drawn again
    /// at 150% beside it (<c>name-150.png</c>, #121) when pictures are asked for (<see cref="OutFolder"/>).
    /// </summary>
    internal static void SaveWindow(Window window, BitmapSource at100, string path, Color backdrop)
    {
        Save(at100, path);
        if (OutFolder is null) { return; }
        BitmapSource at150 = Looks.Picture(window, 1.5, backdrop);
        Xunit.Assert.True(at150.PixelWidth >= at100.PixelWidth * 1.45 && at150.PixelHeight >= at100.PixelHeight * 1.45, $"{Path.GetFileName(path)}: the 150% picture is not drawn larger ({at150.PixelWidth}x{at150.PixelHeight})");
        Save(at150, Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + At(1.5) + ".png"));
    }

    /// <summary>What a shown window holds, drawn at <paramref name="scale"/>: its own page colour, then its content (the frame is drawn around it by a sheet, as Windows would).</summary>
    internal static RenderTargetBitmap ShotOf(Window window, double scale = 1) => Looks.AtScale(window, scale, () =>   // laid out for the picture's scale (#209)
    {
        FrameworkElement content = (FrameworkElement)window.Content;
        RenderTargetBitmap picture = new((int)Math.Floor(content.ActualWidth * scale), (int)Math.Floor(content.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);   // whole pixels only: a fractional width leaves a last column part drawn (as sgc-labs/sgc-shared#57)
        DrawingVisual page = new();
        using (DrawingContext dc = page.RenderOpen()) { dc.DrawRectangle(window.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight)); }
        picture.Render(page);
        picture.Render(content);
        picture.Freeze();
        return picture;
    });

    /// <summary>A shot in a drawn window frame with its title, for a sheet; the shot keeps its own size whatever its scale.</summary>
    internal static Border Cell(BrandMode mode, string title, BitmapSource shot, bool hideTitle, ResizeMode resize = ResizeMode.CanResize)
    {
        Border framed = Framed(mode, title, new Image { Source = shot, Stretch = Stretch.None, SnapsToDevicePixels = true }, hideTitle, resize);
        framed.Margin = new Thickness(0, 0, 28, 28);
        framed.VerticalAlignment = VerticalAlignment.Top;
        framed.HorizontalAlignment = HorizontalAlignment.Left;
        return framed;
    }

    /// <summary>
    /// Draws a sheet of <paramref name="cells"/> at every scale in <see cref="Scales"/> (each made anew for its scale) and writes it as
    /// <c>name-mode.png</c> and <c>name-mode-150.png</c> when pictures are written.
    /// </summary>
    internal static void Sheet(BrandMode mode, string name, Func<double, IEnumerable<Border>> cells, double width = 1590)
    {
        foreach (double scale in Scales)
        {
            WrapPanel sheet = new() { Width = width, Orientation = Orientation.Horizontal };
            foreach (Border cell in cells(scale)) { _ = sheet.Children.Add(cell); }
            BitmapSource picture = Picture(Host(mode, sheet), mode, scale: scale);
            Xunit.Assert.True(picture.PixelWidth > 100 && picture.PixelHeight > 100, name);
            if (OutFolder is { } folder) { Save(picture, Path.Combine(folder, $"{name}-{Slug(mode)}{At(scale)}.png")); }
        }
    }
}
