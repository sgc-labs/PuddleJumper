// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell;
using PjTray = PuddleJumper.App.TrayIconImage;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper's tray icon: its own hand-drawn pixel maps with a health badge, crisp at the sizes Windows shows (16, 20, 24 and
/// 32 pixels at 100%, 125%, 150% and 200% scaling), for a dark taskbar, a light one and high contrast (issue #35).
/// </summary>
public sealed class PuddleJumperTrayIconTests
{
    private static readonly int[] Sizes = [16, 20, 24, 32];
    private static readonly bool[] Bools = [false, true];

    private static TrayLook Look(int size, bool light = false, bool highContrast = false) => new(light, highContrast, Colors.Yellow, Colors.Black, size);

    private static Color[] Pixels(BitmapSource image)
    {
        byte[] bgra = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(bgra, image.PixelWidth * 4, 0);
        Color[] pixels = new Color[image.PixelWidth * image.PixelHeight];
        for (int i = 0; i < pixels.Length; i++) { pixels[i] = Color.FromArgb(bgra[(i * 4) + 3], bgra[(i * 4) + 2], bgra[(i * 4) + 1], bgra[i * 4]); }   // premultiplied
        return pixels;
    }

    /// <summary>What the map says a pixel is, as the premultiplied colour the picture holds.</summary>
    private static Color Expected(TrayMarkLook look, char c)
    {
        if (c == '.') { return Color.FromArgb(0, 0, 0, 0); }
        Color straight = look.ColourOf(c);
        double a = straight.A / 255.0;
        return Color.FromArgb(straight.A, (byte)Math.Round(straight.R * a), (byte)Math.Round(straight.G * a), (byte)Math.Round(straight.B * a));
    }

    private static bool Near(Color a, Color b, int by = 1) =>
        Math.Abs(a.A - b.A) <= by && Math.Abs(a.R - b.R) <= by && Math.Abs(a.G - b.G) <= by && Math.Abs(a.B - b.B) <= by;

    /// <summary>The distance, on the 16 grid scaled to <paramref name="size"/>, from the badge's centre to the pixel's nearest point.</summary>
    private static double DistanceToBadge(int x, int y, int size)
    {
        double s = size / 16.0;
        double cx = TrayCentre * s;
        double nx = Math.Clamp(cx, x, x + 1);
        double ny = Math.Clamp(cx, y, y + 1);
        return Math.Sqrt(((nx - cx) * (nx - cx)) + ((ny - cx) * (ny - cx))) / s;
    }

    private const double TrayCentre = 12.0;
    private const double DiscRadius = 4.4;

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(32)]
    public void TheIconIsExactlyTheSizeWindowsShowsAtThatScaling(int size) => Sta.Run(() =>
    {
        foreach (SummaryLevel level in Enum.GetValues<SummaryLevel>())
        {
            BitmapSource image = PjTray.Render(level, Look(size));
            Assert.Equal(size, image.PixelWidth);
            Assert.Equal(size, image.PixelHeight);
            Assert.True(image.IsFrozen);
            Assert.Equal(PixelFormats.Pbgra32, image.Format);
        }
    });

    [Theory]
    [InlineData(16, false)]
    [InlineData(20, false)]
    [InlineData(24, false)]
    [InlineData(32, false)]
    [InlineData(16, true)]
    [InlineData(20, true)]
    [InlineData(24, true)]
    [InlineData(32, true)]
    public void EveryPixelOfTheMarkIsExactlyThePixelMapsNoSoftEdgeAndNoBlur(int size, bool light) => Sta.Run(() =>
    {
        // The mark is the hand-drawn pixel map, pixel for pixel (doubled for 32): each pixel is the palette's colour or nothing, never
        // a mix, which is what Windows shrinking a 32 pixel picture to 16 would make of it.
        TrayMarkLook look = light ? PjTray.Marks.Light : PjTray.Marks.Dark;
        TrayPixelMap map = look.MapFor(size);
        int step = size / map.Size;
        Assert.Equal(size, step * map.Size);   // 16, 20 and 24 are themselves; 32 is the 16 doubled
        Color[] pixels = Pixels(PjTray.Render(SummaryLevel.Good, Look(size, light)));
        int checkedPixels = 0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (DistanceToBadge(x, y, size) < DiscRadius + 0.5) { continue; }   // the badge's corner
                Color want = Expected(look, map.At(x / step, y / step));
                Assert.True(Near(want, pixels[(y * size) + x]), $"{size} px, ({x},{y}): wanted {want}, got {pixels[(y * size) + x]}");
                checkedPixels++;
            }
        }
        Assert.True(checkedPixels > size * size * 0.5);
    });

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(32)]
    public void TheBadgeNeverTouchesAPixelOfTheMarkAtAnySize(int size)
    {
        // tray-spec.md: the bottom right holds no mark pixel, so the badge covers nothing of the ring or the craft
        foreach (TrayMarkLook look in new[] { PjTray.Marks.Dark, PjTray.Marks.Light, PjTray.Marks.HighContrast })
        {
            TrayPixelMap map = look.MapFor(size);
            int step = size / map.Size;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (map.At(x / step, y / step) == '.') { continue; }
                    Assert.True(DistanceToBadge(x, y, size) >= DiscRadius, $"{size} px: the mark's pixel ({x},{y}) is under the badge ({DistanceToBadge(x, y, size):0.00} from its centre, disc {DiscRadius})");
                }
            }
        }
    }

    [Theory]
    [InlineData(SummaryLevel.Good)]
    [InlineData(SummaryLevel.Paused)]
    [InlineData(SummaryLevel.Warning)]
    [InlineData(SummaryLevel.Problem)]
    public void TheBadgeIsTheLevelsColourAtTheBottomRightAtEverySize(SummaryLevel level) => Sta.Run(() =>
    {
        foreach (int size in Sizes)
        {
            Color[] pixels = Pixels(PjTray.Render(level, Look(size)));
            int at = (int)(TrayCentre * size / 16);
            Color centre = pixels[(at * size) + at];
            Color ink = PjTray.DotColour(level);
            if (level == SummaryLevel.Paused) { Assert.True(Near(Colors.White, centre, 2), $"{size} px: a ring is hollow, white in the middle (was {centre})"); }
            else if (level == SummaryLevel.Warning)
            {
                int below = at + Math.Max(1, size / 16);   // a triangle is thinner at the top: look a little below its middle
                Assert.True(Near(ink, pixels[(below * size) + at], 6), $"{size} px: {pixels[(below * size) + at]}");
            }
            else { Assert.True(Near(ink, centre, 6), $"{size} px: wanted {ink}, got {centre}"); }
            // and white (the disc) is between the badge and the corner of the icon
            Color corner = pixels[((size - 1) * size) + at];
            Assert.True(Near(Colors.White, corner, 16), $"{size} px, below the badge: {corner}");
        }
    });

    [Fact]
    public void TheDiscIsWhiteAroundTheBadgeAndClearBeyondIt() => Sta.Run(() =>
    {
        Color[] pixels = Pixels(PjTray.Render(SummaryLevel.Good, Look(16)));
        Assert.True(Near(Colors.White, pixels[(15 * 16) + 12], 16));   // below the badge, inside the disc
        Assert.Equal(0, pixels[0].A);                                  // the top left corner is clear
        Assert.Equal(0, pixels[(15 * 16)].A);                          // and so is the bottom left, left of the ring
    });

    [Fact]
    public void ALightTaskbarGetsADarkCraftAndADarkTaskbarALightOne() => Sta.Run(() =>
    {
        // the craft's body: the top right of the 16 map is W (light) or D (dark)
        TrayPixelMap map = PjTray.Marks.Dark.MapFor(16);
        int x = -1;
        int y = -1;
        for (int j = 0; j < 16 && x < 0; j++) { for (int i = 0; i < 16; i++) { if (map.At(i, j) == 'W') { (x, y) = (i, j); break; } } }
        Assert.True(x >= 0);
        Color dark = Pixels(PjTray.Render(SummaryLevel.Good, Look(16)))[(y * 16) + x];
        Color light = Pixels(PjTray.Render(SummaryLevel.Good, Look(16, light: true)))[(y * 16) + x];
        Assert.Equal(Color.FromRgb(0xF2, 0xF4, 0xF6), dark);
        Assert.Equal(Color.FromRgb(0x2B, 0x30, 0x37), light);
    });

    [Fact]
    public void InHighContrastTheMarkAndTheBadgeAreTheSystemColoursAndNothingElse() => Sta.Run(() =>
    {
        foreach (SummaryLevel level in Enum.GetValues<SummaryLevel>())
        {
            Color[] pixels = Pixels(PjTray.Render(level, Look(16, highContrast: true)));
            // text colour yellow, window colour black: no pixel is the level's own colour or a colour of the dark palette
            // every opaque pixel is on the line from the window colour (black) to the text colour (yellow): the badge's soft edge is the only mix
            Assert.All(pixels.Where(p => p.A == 255), p => Assert.True(p.B == 0 && p.R == p.G, p.ToString(CultureInfo.InvariantCulture)));
            Assert.Contains(pixels, p => p == Colors.Black);   // the disc
            Assert.Contains(pixels, p => p == Colors.Yellow);
        }
    });

    [Fact]
    public void EveryLevelHasItsOwnShapeAtEverySizeTooSoItNeedsNoColour() => Sta.Run(() =>
    {
        foreach (int size in Sizes)
        {
            foreach (bool highContrast in Bools)
            {
                // the badge's ink: pixels in the badge's box that differ plainly from the disc
                string[] shapes = Enum.GetValues<SummaryLevel>().Select(level =>
                {
                    Color[] pixels = Pixels(PjTray.Render(level, Look(size, highContrast: highContrast)));
                    Color disc = highContrast ? Colors.Black : Colors.White;
                    int from = (int)Math.Floor((TrayCentre - DiscRadius) * size / 16);
                    return string.Concat(Enumerable.Range(from, size - from).SelectMany(y => Enumerable.Range(from, size - from).Select(x =>
                    {
                        Color p = pixels[(y * size) + x];
                        return p.A > 0 && !Near(p, disc, 90) ? '#' : '.';
                    })));
                }).ToArray();
                Assert.Equal(shapes.Length, shapes.Distinct().Count());
                Assert.All(shapes, s => Assert.Contains('#', s));
            }
        }
    });

    [Fact]
    public void EveryLevelHasItsOwnColourSoTheStatesCanBeTold() => Sta.Run(() =>
    {
        Color[] colours = Enum.GetValues<SummaryLevel>().Select(PjTray.DotColour).ToArray();
        Assert.Equal(colours.Length, colours.Distinct().Count());
    });

    [Fact]
    public void ThePixelMapsAreTheOnesInTheLogoFolderAndEveryCharacterHasAColour()
    {
        // what the program carries is what is in the logo folder, which tray-spec.md's maps are copied from
        (string Prefix, TrayMarkLook Look)[] looks = [("map-", PjTray.Marks.Dark), ("map-", PjTray.Marks.Light), ("map-mono-", PjTray.Marks.HighContrast)];
        string[] suffixes = ["", "-light", string.Empty];
        for (int k = 0; k < looks.Length; k++)
        {
            foreach (int size in Sizes[..3])
            {
                string file = Repo.File($"assets/logo-pj/src/{looks[k].Prefix}{size}{suffixes[k]}.txt");
                TrayPixelMap fromFolder = TrayPixelMap.Parse(File.ReadAllText(file));
                TrayPixelMap carried = looks[k].Look.MapFor(size);
                Assert.Equal(size, carried.Size);
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++) { Assert.Equal(fromFolder.At(x, y), carried.At(x, y)); }
                }
            }
        }
    }

    [Fact]
    public void TheTrayGetsAWholeWindowsIconOfTheSizeAskedFor() => Sta.Run(() =>
    {
        foreach (int size in Sizes)
        {
            using System.Drawing.Icon icon = PjTray.RenderIcon(SummaryLevel.Good, Look(size));   // not a RenderTargetBitmap or an image with no address: the tray library crashed the app on both
            Assert.Equal(size, icon.Width);
            Assert.Equal(size, icon.Height);
        }
    });

    [Fact]
    public void TheIconIsDrawnForTheSystemsLookWithoutThrowing() => Sta.Run(() =>
    {
        TrayLook now = TrayLook.Current();
        Assert.InRange(now.Size, 16, 128);
        using System.Drawing.Icon icon = PjTray.RenderIcon(SummaryLevel.Warning, now);
        Assert.Equal(now.Size, icon.Width);
    });

    [Fact]
    public void ForAnySizeBetweenTheMapsTheNearestMapIsScaledWithNoBlur() => Sta.Run(() =>
    {
        // 28 px (175% scaling) is no multiple of a map: the 24 map is taken pixel for nearest pixel, so every pixel is still a palette colour
        TrayMarkLook look = PjTray.Marks.Dark;
        Assert.Equal(24, look.MapFor(28).Size);
        Color[] pixels = Pixels(PjTray.Render(SummaryLevel.Good, Look(28)));
        HashSet<Color> allowed = [Color.FromArgb(0, 0, 0, 0), .. "BPOUWLCE".Select(c => Expected(look, c)), Colors.White, PjTray.DotColour(SummaryLevel.Good)];
        for (int y = 0; y < 28; y++)
        {
            for (int x = 0; x < 28; x++)
            {
                if (DistanceToBadge(x, y, 28) < DiscRadius + 0.7) { continue; }
                Assert.Contains(pixels[(y * 28) + x], allowed);
            }
        }
    });

    [Theory]
    [InlineData(16, 16)]
    [InlineData(20, 20)]
    [InlineData(24, 24)]
    [InlineData(32, 16)]
    [InlineData(40, 20)]
    [InlineData(48, 24)]
    [InlineData(64, 16)]
    [InlineData(18, 16)]
    [InlineData(22, 20)]
    [InlineData(28, 24)]
    public void TheMapUsedForASizeIsOneThatGoesIntoItOrTheNearest(int size, int mapSize) =>
        Assert.Equal(mapSize, PjTray.Marks.Dark.MapFor(size).Size);

    [Theory]
    [InlineData(96u, 16)]
    [InlineData(120u, 20)]
    [InlineData(144u, 24)]
    [InlineData(192u, 32)]
    public void WindowsAsksForTheSizeOfTheScaling(uint dpi, int size) => Assert.Equal(size, TrayIconSize.ForDpi(dpi));

    [Fact]
    public void ALookThatIsTheSameIsEqualSoNothingIsDrawnAgain()
    {
        TrayLook a = Look(16);
        Assert.Equal(a, Look(16));
        Assert.NotEqual(a, Look(20));
        Assert.NotEqual(a, Look(16, light: true));
        Assert.NotEqual(a, Look(16, highContrast: true));
        Assert.Equal(Look(24), a.At(24));
    }

    [Fact]
    public void ABadMapOrSizeIsRefusedNotDrawnWrong()
    {
        Assert.Throws<FormatException>(() => TrayPixelMap.Parse("|....|\n|....|"));
        Assert.Throws<FormatException>(() => TrayPixelMap.Parse(string.Join('\n', Enumerable.Repeat("........", 7))));
        Assert.Throws<ArgumentException>(() => new TrayMarkLook([TrayPixelMap.Parse(string.Join('\n', Enumerable.Repeat("XXXXXXXX", 8)))], new Dictionary<char, Color>()));
        Assert.Throws<ArgumentOutOfRangeException>(() => PjTray.Marks.Dark.MapFor(0));
        Sta.Run(() => Assert.Throws<ArgumentOutOfRangeException>(() => PjTray.Render(SummaryLevel.Good, Look(4))));
    }

    [Fact]
    public void TheSystemsLightTaskbarAnswersWithoutThrowing() => _ = TrayLook.IsLightTaskbar();

    [Fact]
    public void NoTwoLevelsDrawTheSameIcon() => Sta.Run(() =>
    {
        Color[][] all = Enum.GetValues<SummaryLevel>().Select(level => Pixels(PjTray.Render(level, Look(16)))).ToArray();
        for (int i = 0; i < all.Length; i++)
        {
            for (int j = i + 1; j < all.Length; j++) { Assert.False(all[i].SequenceEqual(all[j]), $"levels {i} and {j} draw the same icon"); }
        }
    });
}
