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
/// 32 pixels at 100%, 125%, 150% and 200% scaling), for a dark taskbar, a light one and high contrast.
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
    public void TheMarkIsThePixelMapWithNoBlur(int size, bool light) => Sta.Run(() =>
    {
        // The mark is the hand-drawn pixel map, pixel for pixel (doubled for 48): each pixel is the palette's colour or nothing, never
        // a mix, which is what Windows shrinking a 32 pixel picture to 16 would make of it.
        TrayMarkLook look = light ? PjTray.Marks.Light : PjTray.Marks.Dark;
        TrayPixelMap map = look.MapFor(size);
        int step = size / map.Size;
        Assert.Equal(size, step * map.Size);   // each has a map of its own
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
        Assert.True(checkedPixels > 0.5 * size * size);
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
    public void TheBadgeShowsTheLevelsColourAtEverySize(SummaryLevel level) => Sta.Run(() =>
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
    public void ThePausedRingIsDarkEnoughOnTheWhiteDisc() => Sta.Run(() =>
    {
        // a thin #8A8A8A ring (3.4 to 1 on white, lightened further by smoothing) was a faint blur on a light taskbar, where the disc does not stand out
        Assert.True(Looks.Ratio(PjTray.DotColour(SummaryLevel.Paused), Colors.White) >= 5.5, "the ring's colour is over 5.5 to 1 on the disc");   // the family's Paused colour, #5B6675, is 5.8 to 1 on white
        foreach (int size in Sizes)
        {
            foreach (bool light in Bools)
            {
                Color[] pixels = Pixels(PjTray.Render(SummaryLevel.Paused, Look(size, light)));
                int strong = 0;
                double best = 1;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        if (DistanceToBadge(x, y, size) > 4.4) { continue; }   // on the disc
                        Color c = pixels[(y * size) + x];
                        if (c.A != 255) { continue; }
                        double ratio = Looks.Ratio(c, Colors.White);
                        if (ratio >= 3) { strong++; }
                        best = Math.Max(best, ratio);
                    }
                }
                Assert.True(best >= 4.5, $"{size} px, light {light}: the ring's darkest pixel is only {best:0.0} to 1 on white");
                Assert.True(strong >= 10 * size * size / 256, $"{size} px, light {light}: only {strong} pixels of the ring are 3 to 1 or more on white");
            }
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
    public void TheCraftIsDarkOnALightTaskbarAndLightOnDark() => Sta.Run(() =>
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
    public void HighContrastUsesOnlyTheSystemColours() => Sta.Run(() =>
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
    public void EveryLevelHasItsOwnShapeAtEverySizeAndContrast() => Sta.Run(() =>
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
    public void ThePixelMapsMatchTheLogoFolder()
    {
        // what the program carries is what is in the logo folder
        (string Prefix, TrayMarkLook Look)[] looks = [("map-", PjTray.Marks.Dark), ("map-", PjTray.Marks.Light), ("map-mono-", PjTray.Marks.HighContrast)];
        string[] suffixes = ["", "-light", string.Empty];
        for (int k = 0; k < looks.Length; k++)
        {
            foreach (int size in Sizes)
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

    [Theory]
    [InlineData(48)]
    [InlineData(64)]
    public void DoubledAndTripledMapsStayPaletteColours(int size) => Sta.Run(() =>
    {
        // 48 and 64 (300%, 400%): each map pixel becomes a hard square, with no blur
        TrayMarkLook look = PjTray.Marks.Dark;
        Color[] pixels = Pixels(PjTray.Render(SummaryLevel.Good, Look(size)));
        HashSet<Color> allowed = [Color.FromArgb(0, 0, 0, 0), .. "BUWLCE".Select(c => Expected(look, c)), Colors.White, PjTray.DotColour(SummaryLevel.Good)];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (DistanceToBadge(x, y, size) < DiscRadius + 0.7) { continue; }
                Assert.Contains(pixels[(y * size) + x], allowed);
            }
        }
    });

    [Theory]
    [InlineData(28, 24)]
    [InlineData(36, 32)]
    public void BetweenTheMapsTheMarkKeepsAllItsInkAndNoMore(int size, int mapSize) => Sta.Run(() =>
    {
        // 28 and 36 (175%, 225%) are no multiple of a map: each pixel takes its share of the nearest map's pixels, so the mark has the
        // same ink for its size as there, where nearest-neighbour doubled some columns and not others
        Assert.Equal(mapSize, PjTray.Marks.Dark.MapFor(size).Size);
        double Ink(int at)
        {
            Color[] pixels = Pixels(PjTray.Render(SummaryLevel.Good, Look(at)));
            double sum = 0;
            for (int y = 0; y < at; y++)
            {
                for (int x = 0; x < at; x++)
                {
                    if (DistanceToBadge(x, y, at) < DiscRadius + 0.7) { continue; }
                    sum += pixels[(y * at) + x].A / 255.0;
                }
            }
            return sum / at / at;
        }
        double want = Ink(mapSize), got = Ink(size);
        Assert.True(Math.Abs(got - want) < 0.03 * want, $"{size} px: {got:0.0000} of each pixel inked, against {want:0.0000} at {mapSize}");
    });

    [Theory]
    [InlineData(16, 16)]
    [InlineData(20, 20)]
    [InlineData(24, 24)]
    [InlineData(32, 32)]
    [InlineData(40, 20)]
    [InlineData(48, 24)]
    [InlineData(64, 32)]
    [InlineData(36, 32)]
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

    /// <summary>
    /// The small maps as redrawn for issue #80, row for row. A map changed in the logo folder fails here until this is changed with it,
    /// so the three readings the redraw removed cannot come back unseen.
    /// </summary>
    private static readonly Dictionary<string, string[]> RedrawnMaps = new()
    {
        ["map-16"] = [
            "..........WW....",
            ".........WWWW...",
            "........WCCWW...",
            ".......WWCCW....",
            ".....LWWWWW.....",
            "...WWWWWWW......",
            "......EWW.......",
            ".......WL.......",
            ".......W........",
            ".BB....W........",
            "BUBB............",
            "BUUBB...........",
            "BBUUB...........",
            ".BUUUB..........",
            ".BBUUB..........",
            "..BBB..........."
        ],
        ["map-20"] = [
            "....................",
            "..............WW....",
            ".............WWWW...",
            "............WWCWW...",
            ".........LLWWCWW....",
            ".........WWWWWW.....",
            "..........WWWW......",
            ".........WWWWL......",
            ".........EW.WL......",
            "....................",
            "BUUBB...............",
            "BUUUBB..............",
            "BBUUUBB.............",
            ".BUUUUBB............",
            ".BBUUUUB............",
            "..BUUUUBB...........",
            "..BBUUUBB...........",
            "....BUUBB...........",
            ".....BBB............",
            "...................."
        ],
        ["map-24"] = [
            "........................",
            "..................WW....",
            ".................WWWW...",
            "................WWCWW...",
            "...............WWCWW....",
            "...........LLLWWCWW.....",
            "...........WWWWWWW......",
            ".............WWWW.......",
            "............WWWWL.......",
            "............EW.WL.......",
            "...............WL.......",
            "........................",
            "BUUUBB..................",
            "BUUUUBB.................",
            "BBUUUUBB................",
            ".BUUUUUBB...............",
            ".BUUUUUUBB..............",
            ".BBUUUUUUB..............",
            "..BBUUUUUB..............",
            "...BBUUUUBB.............",
            "....BBUUUUB.............",
            ".....BBUUUB.............",
            "......BBBB..............",
            "........................"
        ],
        ["map-16-light"] = [
            "..........DD....",
            ".........DDDD...",
            "........DBBDD...",
            ".......DDBBD....",
            ".....LDDDDD.....",
            "...DDDDDDD......",
            "......EDD.......",
            ".......DL.......",
            ".......D........",
            ".BB....D........",
            "BUBB............",
            "BUUBB...........",
            "BBUUB...........",
            ".BUUUB..........",
            ".BBUUB..........",
            "..BBB..........."
        ],
        ["map-20-light"] = [
            "....................",
            "..............DD....",
            ".............DDDD...",
            "............DDBDD...",
            ".........LLDDBDD....",
            ".........DDDDDD.....",
            "..........DDDD......",
            ".........DDDDL......",
            ".........ED.DL......",
            "....................",
            "BUUBB...............",
            "BUUUBB..............",
            "BBUUUBB.............",
            ".BUUUUBB............",
            ".BBUUUUB............",
            "..BUUUUBB...........",
            "..BBUUUBB...........",
            "....BUUBB...........",
            ".....BBB............",
            "...................."
        ],
        ["map-24-light"] = [
            "........................",
            "..................DD....",
            ".................DDDD...",
            "................DDBDD...",
            "...............DDBDD....",
            "...........LLLDDBDD.....",
            "...........DDDDDDD......",
            ".............DDDD.......",
            "............DDDDL.......",
            "............ED.DL.......",
            "...............DL.......",
            "........................",
            "BUUUBB..................",
            "BUUUUBB.................",
            "BBUUUUBB................",
            ".BUUUUUBB...............",
            ".BUUUUUUBB..............",
            ".BBUUUUUUB..............",
            "..BBUUUUUB..............",
            "...BBUUUUBB.............",
            "....BBUUUUB.............",
            ".....BBUUUB.............",
            "......BBBB..............",
            "........................"
        ],
        ["map-mono-16"] = [
            "..........##....",
            ".........####...",
            "........##.##...",
            ".......##.##....",
            ".....######.....",
            "....######......",
            ".......##.......",
            ".......##.......",
            ".......#........",
            "................",
            "###.............",
            "#.##............",
            "#..##...........",
            "##..##..........",
            ".##..#..........",
            "..####.........."
        ],
        ["map-mono-20"] = [
            "....................",
            "..............##....",
            ".............####...",
            "............##.##...",
            ".........####.##....",
            ".........######.....",
            "..........####......",
            ".........#####......",
            "..........#.##......",
            "....................",
            "....................",
            "....................",
            "###.................",
            "#.##................",
            "#..##...............",
            "##..##..............",
            ".##..##.............",
            "..##..#.............",
            "...####.............",
            "...................."
        ],
        ["map-mono-24"] = [
            "........................",
            "..................##....",
            ".................####...",
            "................##.##...",
            "...............##.##....",
            "...........#####.##.....",
            "...........#######......",
            ".............####.......",
            "............#####.......",
            ".............#.##.......",
            "...............##.......",
            "........................",
            "........................",
            "........................",
            "###.....................",
            "#.##....................",
            "#..##...................",
            "##..##..................",
            ".##..##.................",
            "..##..##................",
            "...##..#................",
            "....##.#................",
            ".....###................",
            "........................"
        ],
        ["map-32"] = [
            "................................",
            "................................",
            "........................WWW.....",
            "......................WWWWW.....",
            ".....................WWWWWW.....",
            "....................WWCCWW......",
            "..............LLLLWWWCCCWW......",
            "..............WWWWWWWCCWW.......",
            "................WWWWWWWW........",
            ".................WWWWWW.........",
            "................WWWWWWW.........",
            "...............WWWWWWWL.........",
            "...............EWWW.WWL.........",
            "...............EEW...WL.........",
            ".....................WL.........",
            "................................",
            "................................",
            ".BBBB...........................",
            "BBBBBBB.........................",
            "BBUUUBBB........................",
            "BBUUUUBBB.......................",
            "BBUUUUUBBB......................",
            ".BBUUUUUBBB.....................",
            ".BBBUUUUUBBB....................",
            "..BBBUUUUUBBB...................",
            "...BBBUUUUUBB...................",
            "....BBBUUUUUBB..................",
            ".....BBBUUUUBB..................",
            "......BBBUUUBB..................",
            ".......BBBBBBB..................",
            ".........BBBB...................",
            "................................"
        ],
        ["map-32-light"] = [
            "................................",
            "................................",
            "........................DDD.....",
            "......................DDDDD.....",
            ".....................DDDDDD.....",
            "....................DDBBDD......",
            "..............LLLLDDDBBBDD......",
            "..............DDDDDDDBBDD.......",
            "................DDDDDDDD........",
            ".................DDDDDD.........",
            "................DDDDDDD.........",
            "...............DDDDDDDL.........",
            "...............EDDD.DDL.........",
            "...............EED...DL.........",
            ".....................DL.........",
            "................................",
            "................................",
            ".BBBB...........................",
            "BBBBBBB.........................",
            "BBUUUBBB........................",
            "BBUUUUBBB.......................",
            "BBUUUUUBBB......................",
            ".BBUUUUUBBB.....................",
            ".BBBUUUUUBBB....................",
            "..BBBUUUUUBBB...................",
            "...BBBUUUUUBB...................",
            "....BBBUUUUUBB..................",
            ".....BBBUUUUBB..................",
            "......BBBUUUBB..................",
            ".......BBBBBBB..................",
            ".........BBBB...................",
            "................................"
        ],
        ["map-mono-32"] = [
            "................................",
            "................................",
            "........................###.....",
            "......................#####.....",
            ".....................######.....",
            "....................##..##......",
            "..............#######...##......",
            "..............#######..##.......",
            "................########........",
            ".................######.........",
            "................#######.........",
            "...............########.........",
            "................###.###.........",
            ".................#...##.........",
            ".....................##.........",
            "................................",
            "................................",
            "................................",
            "................................",
            "####............................",
            "#..##...........................",
            "#...##..........................",
            "##...##.........................",
            ".##...##........................",
            "..##...##.......................",
            "...##...##......................",
            "....##...##.....................",
            ".....##...#.....................",
            "......##..#.....................",
            ".......####.....................",
            "................................",
            "................................"
        ],
    };

    private static char[][] Rows(string[] rows) => [.. rows.Select(r => r.ToCharArray())];

    private static List<(int X, int Y)> Where(char[][] g, Func<char, bool> pick)
    {
        List<(int, int)> found = [];
        for (int y = 0; y < g.Length; y++) { for (int x = 0; x < g[y].Length; x++) { if (pick(g[y][x])) { found.Add((x, y)); } } }
        return found;
    }

    /// <summary>
    /// The ring's pixels among a map's mark pixels: the edge-joined piece that holds the lowest pixel (the leftmost of the lowest row),
    /// since the ring is tucked into the bottom-left corner and the craft is a separate piece up and to the right of it. A colour alone
    /// does not tell them apart (the light taskbar's craft has a blue canopy), nor does a fixed corner (at 16 the craft's lower wing
    /// reaches down past the middle). If the craft touched the ring, the two would be one piece and the craft would come out empty.
    /// </summary>
    private static List<(int X, int Y)> RingOf(List<(int X, int Y)> all)
    {
        HashSet<(int, int)> left = [.. all];
        (int X, int Y) start = all.OrderByDescending(p => p.Y).ThenBy(p => p.X).First();
        List<(int X, int Y)> ring = [start];
        _ = left.Remove(start);
        Stack<(int X, int Y)> todo = new([start]);
        while (todo.Count > 0)
        {
            (int x, int y) = todo.Pop();
            foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                if (left.Remove((x + dx, y + dy))) { todo.Push((x + dx, y + dy)); ring.Add((x + dx, y + dy)); }
            }
        }
        return ring;
    }

    /// <summary>The number of pieces the pixels make when only a shared edge joins two of them.</summary>
    private static int Pieces(List<(int X, int Y)> pixels)
    {
        HashSet<(int, int)> left = [.. pixels];
        int pieces = 0;
        while (left.Count > 0)
        {
            pieces++;
            Stack<(int X, int Y)> todo = new([left.First()]);
            _ = left.Remove(todo.Peek());
            while (todo.Count > 0)
            {
                (int x, int y) = todo.Pop();
                foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    if (left.Remove((x + dx, y + dy))) { todo.Push((x + dx, y + dy)); }
                }
            }
        }
        return pieces;
    }

    /// <summary>The fewest clear pixels on a straight or diagonal line between two sets of pixels (the smallest Chebyshev distance, less one).</summary>
    private static int Gap(List<(int X, int Y)> a, List<(int X, int Y)> b) =>
        a.Min(p => b.Min(q => Math.Max(Math.Abs(p.X - q.X), Math.Abs(p.Y - q.Y)))) - 1;

    [Theory]
    [InlineData("map-16")]
    [InlineData("map-20")]
    [InlineData("map-24")]
    [InlineData("map-32")]
    [InlineData("map-16-light")]
    [InlineData("map-20-light")]
    [InlineData("map-24-light")]
    [InlineData("map-32-light")]
    [InlineData("map-mono-16")]
    [InlineData("map-mono-20")]
    [InlineData("map-mono-24")]
    [InlineData("map-mono-32")]
    public void SmallMapsInFolderAndProgramMatchTheRedrawnRows(string name)
    {
        string[] want = RedrawnMaps[name];
        string[] inFolder = [.. File.ReadAllText(Repo.File($"assets/logo-pj/src/{name}.txt")).Split('\n')
            .Select(r => r.Trim().Trim('|')).Where(r => r.Length > 0)];
        Assert.Equal(want, inFolder);
        int size = want.Length;
        TrayMarkLook look = name.StartsWith("map-mono-", StringComparison.Ordinal) ? PjTray.Marks.HighContrast
            : name.EndsWith("-light", StringComparison.Ordinal) ? PjTray.Marks.Light : PjTray.Marks.Dark;
        TrayPixelMap carried = look.MapFor(size);
        Assert.Equal(size, carried.Size);
        for (int y = 0; y < size; y++) { Assert.Equal(want[y], string.Concat(Enumerable.Range(0, size).Select(x => carried.At(x, y)))); }
    }

    [Fact]
    public void TheRingIsOneBlueAndTheEngineGlowIsTheOnlyOrange()
    {
        // a ring that goes from blue to orange reads as split. The palette has the one blue, no mauve between and no orange ring.
        Color blue = Color.FromRgb(0x33, 0x8C, 0xED);
        Color orange = Color.FromRgb(0xE7, 0x66, 0x24);
        foreach (TrayMarkLook look in new[] { PjTray.Marks.Dark, PjTray.Marks.Light })
        {
            Assert.Equal(blue, look.ColourOf('B'));
            Assert.Equal(Color.FromArgb(0x47, 0x33, 0x8C, 0xED), look.ColourOf('U'));   // its surface: the same blue at 28%
            Assert.Equal(orange, look.ColourOf('E'));
            Assert.Equal(Color.FromRgb(0x6B, 0x73, 0x7C), look.ColourOf('L'));
            Assert.Throws<KeyNotFoundException>(() => look.ColourOf('P'));   // the mauve where the old ring turned
            Assert.Throws<KeyNotFoundException>(() => look.ColourOf('O'));   // the old ring's orange side
        }
        Assert.Equal(Color.FromRgb(0xF2, 0xF4, 0xF6), PjTray.Marks.Dark.ColourOf('W'));
        Assert.Equal(Color.FromRgb(0x24, 0x40, 0x5E), PjTray.Marks.Dark.ColourOf('C'));
        Assert.Equal(Color.FromRgb(0x2B, 0x30, 0x37), PjTray.Marks.Light.ColourOf('D'));
        foreach ((string name, string[] rows) in RedrawnMaps.Where(m => !m.Key.Contains("mono", StringComparison.Ordinal)))
        {
            char[][] g = Rows(rows);
            Assert.Empty(Where(g, c => c is 'P' or 'O'));
            List<(int X, int Y)> glow = Where(g, c => c == 'E');
            int pixels = name.Contains("32", StringComparison.Ordinal) ? 3 : 1;
            Assert.True(glow.Count == pixels, $"{name}: {pixels} of engine glow, not {glow.Count}");
            // the glow touches the craft along an edge: it is its engine, not a speck
            (int gx, int gy) = glow[0];
            Assert.Contains(new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }, d => g[gy + d.Item2][gx + d.Item1] is 'W' or 'D');
            // every ring pixel (B or U) is blue: nothing of the ring is E, and every E is in the craft's half of the map (above the ring's rows)
            List<(int X, int Y)> ring = RingOf(Where(g, c => c != '.'));
            Assert.All(ring, p => Assert.True(g[p.Y][p.X] is 'B' or 'U', $"{name}: ({p.X},{p.Y}) of the ring is not blue"));
            Assert.True(glow[0].Y < ring.Min(p => p.Y), $"{name}: the engine glow sits above the whole ring");
        }
    }

    [Theory]
    [InlineData(16, 2)]   // at 16 the smaller ring sits close behind the slimmer ship
    [InlineData(20, 3)]
    [InlineData(24, 3)]
    [InlineData(32, 4)]
    public void TheSmallCraftIsBluntAndTheRingIsOnePiece(int size, int minimumGap)
    {
        foreach (string name in new[] { $"map-{size}", $"map-{size}-light" })
        {
            char[][] g = Rows(RedrawnMaps[name]);
            List<(int X, int Y)> all = Where(g, c => c != '.');
            List<(int X, int Y)> ring = RingOf(all);
            List<(int X, int Y)> craft = [.. all.Except(ring)];
            Assert.Equal(1, Pieces(craft));
            Assert.Equal(1, Pieces(ring));
            Assert.True(Gap(ring, craft) >= minimumGap, $"{name}: {Gap(ring, craft)} clear pixels between ring and craft");
            // no single pixel point: the craft's top row and its right column each hold at least two pixels
            int top = craft.Min(p => p.Y);
            int right = craft.Max(p => p.X);
            Assert.True(craft.Count(p => p.Y == top) >= 2, $"{name}: the nose's top row is one pixel, a point");
            Assert.True(craft.Count(p => p.X == right) >= 2, $"{name}: the nose's right column is one pixel, a point");
            // a craft, not an arrow: at least 7 pixels across each way and 28 pixels or more (16 is slimmer than 20 and 24, but still a craft)
            Assert.True(craft.Max(p => p.X) - craft.Min(p => p.X) >= 6 && craft.Max(p => p.Y) - craft.Min(p => p.Y) >= 6, name);
            Assert.True(craft.Count >= 28, $"{name}: {craft.Count} pixels is a thin arrow");
        }
        // the canopy is set into the body: every canopy pixel has body (W or D) on all four sides
        char[][] dark = Rows(RedrawnMaps[$"map-{size}"]);
        foreach ((int x, int y) in Where(dark, c => c == 'C'))
        {
            Assert.All(new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }, d => Assert.True(dark[y + d.Item2][x + d.Item1] is 'W' or 'C', $"map-{size}: the canopy at ({x},{y}) is on the body's edge"));
        }
    }

    [Theory]
    [InlineData(16, 3)]
    [InlineData(20, 5)]
    [InlineData(24, 7)]
    [InlineData(32, 8)]
    public void TheOneColourMarksHaveAWiderGapAndAThinFlatRing(int size, int minimumGap)
    {
        char[][] g = Rows(RedrawnMaps[$"map-mono-{size}"]);
        List<(int X, int Y)> all = Where(g, c => c == '#');
        Assert.Equal(2, Pieces(all));   // the ring and the craft, with nothing joining them
        List<(int X, int Y)> ring = RingOf(all);
        List<(int X, int Y)> craft = [.. all.Except(ring)];
        Assert.Equal(1, Pieces(ring));
        Assert.Equal(1, Pieces(craft));
        Assert.True(Gap(ring, craft) >= minimumGap, $"mono {size}: {Gap(ring, craft)} clear pixels between ring and craft");
        List<(int X, int Y)> colourAll = Where(Rows(RedrawnMaps[$"map-{size}"]), c => c != '.');
        List<(int X, int Y)> colourRing = RingOf(colourAll);
        List<(int X, int Y)> colourCraft = [.. colourAll.Except(colourRing)];
        Assert.True(Gap(ring, craft) > Gap(colourRing, colourCraft), $"mono {size}: the gap is no wider than the coloured mark's");
        // a thin ring: a one pixel wall, so few pixels for its size
        Assert.True(ring.Count <= 3 * size / 2 + 4, $"mono {size}: the ring has {ring.Count} pixels, not a thin line");
        // no orange and no colour at all: one palette entry, black, which the painter swaps for the system's text colour
        Assert.Equal(Colors.Black, PjTray.Marks.HighContrast.ColourOf('#'));
    }
}
