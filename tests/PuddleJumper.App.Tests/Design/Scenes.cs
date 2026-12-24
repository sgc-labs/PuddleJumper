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
            return Looks.AtScale(holder, scale, () =>   // laid out for the picture's scale, not the machine's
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
    /// The scales the pictures are drawn at (DESIGN_SYSTEM §12): 100%, and when pictures are written also 150%, drawn again at 144 dpi rather than
    /// stretched, so text and hairlines are as Windows draws them at 150%. A normal test run draws 100% only.
    /// </summary>
    internal static double[] Scales => OutFolder is null ? [1.0] : [1.0, 1.5];

    /// <summary>What a picture's file name says of its scale: nothing at 100%, "-150" at 150%.</summary>
    internal static string At(double scale)
    {
        int percent = (int)Math.Round(scale * 100);
        return percent == 100 ? string.Empty : "-" + percent.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// How tall a window may be in a picture, in device pixels: the usable height of a 1366x768 laptop screen (768, less a 48 pixel taskbar). A window taller than
    /// that is shown as Windows would show it there, scrolling inside it, never as a window no screen holds (sgc-labs/PuddleJumper#244).
    /// </summary>
    internal const double LaptopWorkHeight = 720;

    /// <summary>The height, in layout units, a window may have: <see cref="LaptopWorkHeight"/> at 100%. A picture at 150% is the same window on a larger screen, not a smaller window.</summary>
    internal static double LaptopHeightAt(double scale) => LaptopWorkHeight;

    /// <summary>Gives a window the height of a laptop screen at a scale, no more than its own limit already was; returns that limit, to put back.</summary>
    internal static double HoldToLaptop(Window window, double scale)
    {
        double was = window.MaxHeight;
        window.MaxHeight = Math.Min(was, LaptopHeightAt(scale));
        window.UpdateLayout();
        return was;
    }

    /// <summary>
    /// A shown window's picture as a person with a laptop screen sees it: no taller than the screen, every scroll area at its top, or (<paramref name="bottom"/>)
    /// every one scrolled to its end. Null for <paramref name="bottom"/> when nothing in the window scrolls at this scale.
    /// </summary>
    internal static BitmapSource? LaptopPicture(Window window, double scale, Color backdrop, bool bottom) => LaptopWith(window, scale, bottom, () => Looks.Picture(window, scale, backdrop));

    /// <summary>What a shown window holds (<see cref="ShotOf"/>), held to a laptop screen with its scroll areas at their top or (<paramref name="bottom"/>) at their end; null for <paramref name="bottom"/> when nothing scrolls.</summary>
    internal static RenderTargetBitmap? LaptopShot(Window window, double scale, bool bottom = false) => LaptopWith(window, scale, bottom, () => ShotOf(window, scale));

    private static T? LaptopWith<T>(Window window, double scale, bool bottom, Func<T> draw) where T : class
    {
        double was = HoldToLaptop(window, scale);
        try
        {
            return Looks.AtScale(window, scale, () =>
            {
                ScrollViewer[] scrolls = [.. Looks.Walk(window).OfType<ScrollViewer>()];
                foreach (ScrollViewer scroll in scrolls) { scroll.ScrollToTop(); }
                window.UpdateLayout();
                if (bottom)
                {
                    if (!scrolls.Any(s => s.ScrollableHeight > 0.5)) { return null; }
                    foreach (ScrollViewer scroll in scrolls) { scroll.ScrollToEnd(); }
                    window.UpdateLayout();
                }
                return draw();
            });
        }
        finally
        {
            window.MaxHeight = was;
            window.UpdateLayout();
        }
    }

    /// <summary>
    /// Writes a real window's pictures to <paramref name="path"/> when they are asked for (<see cref="OutFolder"/>): the window as a 1366x768 laptop screen shows it
    /// (no taller than its usable height, every scroll area at its top), the same drawn again at 150% beside it (<c>name-150.png</c>), and for a window that scrolls
    /// the same scrolled to its end (<c>name-bottom.png</c>, <c>name-bottom-150.png</c>). <paramref name="at100"/> is the whole window as the caller drew and checked it.
    /// </summary>
    internal static void SaveWindow(Window window, BitmapSource at100, string path, Color backdrop)
    {
        if (OutFolder is null) { Save(at100, path); return; }
        string folder = Path.GetDirectoryName(path)!;
        string stem = Path.GetFileNameWithoutExtension(path);
        BitmapSource top100 = LaptopPicture(window, 1, backdrop, bottom: false)!;
        BitmapSource top150 = LaptopPicture(window, 1.5, backdrop, bottom: false)!;
        BitmapSource? bottom100 = LaptopPicture(window, 1, backdrop, bottom: true);
        BitmapSource? bottom150 = LaptopPicture(window, 1.5, backdrop, bottom: true);
        bool scrolls = bottom100 is not null || bottom150 is not null;
        Xunit.Assert.True(top150.PixelWidth >= top100.PixelWidth * 1.45 && (scrolls || top150.PixelHeight >= top100.PixelHeight * 1.45), $"{Path.GetFileName(path)}: the 150% picture is not drawn larger ({top150.PixelWidth}x{top150.PixelHeight})");
        Xunit.Assert.True(top100.PixelHeight <= LaptopWorkHeight && top150.PixelHeight <= LaptopWorkHeight * 1.5, $"{Path.GetFileName(path)}: the picture is taller than a laptop screen ({top100.PixelHeight} and {top150.PixelHeight} pixels)");
        Save(top100, path);
        Save(top150, Path.Combine(folder, stem + At(1.5) + ".png"));
        if (bottom100 is not null) { Save(bottom100, Path.Combine(folder, stem + "-bottom.png")); }
        if (bottom150 is not null) { Save(bottom150, Path.Combine(folder, stem + "-bottom" + At(1.5) + ".png")); }
    }

    /// <summary>
    /// A shown window's picture as a laptop screen shows it, scrolled from the top until <paramref name="part"/> is in view: at 100%, and written to <paramref name="path"/> with, when pictures
    /// are asked for, the same at 150% beside it (<c>name-150.png</c>). Fails where the part is not in view, or the scrolling changed nothing: it would be the picture of the top once more.
    /// </summary>
    internal static BitmapSource SaveScrolledTo(Window window, FrameworkElement part, string path, Color backdrop)
    {
        BitmapSource? first = null;
        foreach (double scale in Scales)
        {
            BitmapSource top = LaptopPicture(window, scale, backdrop, bottom: false)!;
            BitmapSource scrolled = LaptopWith(window, scale, bottom: false, () =>
            {
                part.BringIntoView();
                window.UpdateLayout();
                DependencyObject above = VisualTreeHelper.GetParent(part);
                while (above is not ScrollViewer) { above = VisualTreeHelper.GetParent(above); }
                ScrollViewer area = (ScrollViewer)above;
                Rect box = part.TransformToAncestor(area).TransformBounds(new Rect(part.RenderSize));
                double seen = Math.Min(box.Bottom, area.ViewportHeight) - Math.Max(box.Top, 0);
                Xunit.Assert.True(seen >= Math.Min(box.Height, area.ViewportHeight) - 1, $"{Path.GetFileName(path)}: {seen:0} of the part's {box.Height:0} is in view");
                return Looks.Picture(window, scale, backdrop);
            })!;
            string file = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + At(scale) + ".png");
            Xunit.Assert.False(SamePixels(top, scrolled), $"{Path.GetFileName(file)}: the same picture as the window's top");
            Save(scrolled, file);
            first ??= scrolled;
        }
        return first!;
    }

    private static bool SamePixels(BitmapSource one, BitmapSource other)
    {
        if (one.PixelWidth != other.PixelWidth || one.PixelHeight != other.PixelHeight) { return false; }
        return Pixels(one).AsSpan().SequenceEqual(Pixels(other));

        static byte[] Pixels(BitmapSource picture)
        {
            FormatConvertedBitmap plain = new(picture, PixelFormats.Bgra32, null, 0);
            byte[] pixels = new byte[plain.PixelWidth * plain.PixelHeight * 4];
            plain.CopyPixels(pixels, plain.PixelWidth * 4, 0);
            return pixels;
        }
    }

    /// <summary>What a shown window holds, drawn at <paramref name="scale"/>: its own page colour, then its content (the frame is drawn around it by a sheet, as Windows would).</summary>
    internal static RenderTargetBitmap ShotOf(Window window, double scale = 1) => Looks.AtScale(window, scale, () =>   // laid out for the picture's scale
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
