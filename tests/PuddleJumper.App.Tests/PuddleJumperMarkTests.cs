// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using System.Xml.Linq;
using PjMark = PuddleJumper.App.PuddleJumperMark;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's mark in WPF: mark.svg's picture, still or in its slow snowfall (issue #33).</summary>
public sealed class PuddleJumperMarkTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    // the mark as it is drawn outside high contrast, whatever the PC running the tests is set to (the setting is read when the mark is made)
    private static PjMark InColour(bool still)
    {
        using IDisposable off = Sgc.Shell.Contrast.Force(false);
        return PjMark.Create(still);
    }

    private static XElement MarkSvg() => XDocument.Load(Repo.File("assets/logo-pj/mark.svg")).Root!;

    private static double Num(XElement e, string attribute) =>
        double.Parse((string)e.Attribute(attribute)!, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static (double At, double Value)[] Frames(DoubleAnimationUsingKeyFrames k) =>
        k.KeyFrames.Cast<DoubleKeyFrame>().Select(f => (f.KeyTime.TimeSpan.TotalSeconds, f.Value)).ToArray();

    /// <summary>Whether WPF is animating the mark: its first flake's fall is a sign for all of it.</summary>
    internal static bool Animated(PjMark m) => m.Sky.Children[0].RenderTransform.HasAnimatedProperties;

    /// <summary>How far the mark's storyboard has run, from when it first began.</summary>
    internal static TimeSpan Now(PjMark m) => m.Story!.GetCurrentTime(m.Root) ?? TimeSpan.Zero;

    /// <summary>The high contrast mark's two shapes: the ring, then the craft.</summary>
    internal static Path[] OneColourParts(PjMark m)
    {
        var art = Assert.IsType<Canvas>(Assert.Single(m.Root.Children.Cast<UIElement>()));
        return [.. art.Children.Cast<Path>()];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InHighContrastTheMarkIsTheRingAndTheCraftInOneColourAndStill(bool still) => Sta.Run(() =>
    {
        using IDisposable high = Sgc.Shell.Contrast.Force(true);
        PjMark m = PjMark.Create(still);
        Assert.True(m.IsStill);
        Assert.Equal(PjMark.GridSize, m.Root.Width);
        Assert.Equal(PjMark.GridSize, m.Root.Height);
        Path[] parts = OneColourParts(m);
        Assert.Equal(2, parts.Length);   // no tile, stars, surface or glow
        Assert.Null(parts[0].Fill);
        Assert.Null(parts[1].Stroke);

        Border host = new() { Child = m.Root };
        host.Resources["Brand.HeaderText"] = Brushes.Magenta;   // the only colour the two ask for
        Assert.Same(Brushes.Magenta, parts[0].Stroke);
        Assert.Same(Brushes.Magenta, parts[1].Fill);

        // it fills the room the tile takes in the colour mark, in the middle of the grid
        host.Measure(new Size(PjMark.GridSize, PjMark.GridSize));
        host.Arrange(new Rect(0, 0, PjMark.GridSize, PjMark.GridSize));
        host.UpdateLayout();
        RenderTargetBitmap shot = new((int)PjMark.GridSize, (int)PjMark.GridSize, 96, 96, PixelFormats.Pbgra32);
        shot.Render(host);
        Rect drawn = Painted(shot);
        Assert.InRange(Math.Max(drawn.Width, drawn.Height), 214, 232);
        Assert.InRange(drawn.X + (drawn.Width / 2), 124, 132);
        Assert.InRange(drawn.Y + (drawn.Height / 2), 124, 132);
    });

    /// <summary>The box round every pixel that has anything painted in it.</summary>
    private static Rect Painted(RenderTargetBitmap shot)
    {
        int width = shot.PixelWidth, height = shot.PixelHeight;
        byte[] pixels = new byte[width * height * 4];
        shot.CopyPixels(pixels, width * 4, 0);
        Rect box = Rect.Empty;
        for (int i = 0; i < width * height; i++)
        {
            if (pixels[(i * 4) + 3] > 0) { box.Union(new Rect(i % width, i / width, 1, 1)); }
        }
        return box;
    }

    [Fact]
    public void TheOneColourMarkIsMarkMonoSvgs() => Sta.Run(() =>
    {
        XElement svg = XDocument.Load(Repo.File("assets/logo-pj/mark-mono.svg")).Root!;
        XElement ellipse = svg.Descendants(Svg + "ellipse").Single();
        using IDisposable high = Sgc.Shell.Contrast.Force(true);
        Path[] parts = OneColourParts(PjMark.Create(still: true));

        var ring = Assert.IsType<EllipseGeometry>(parts[0].Data);
        Assert.Equal((Num(ellipse, "cx"), Num(ellipse, "cy"), Num(ellipse, "rx"), Num(ellipse, "ry")), (ring.Center.X, ring.Center.Y, ring.RadiusX, ring.RadiusY));
        Assert.Equal(Num(ellipse, "stroke-width"), parts[0].StrokeThickness);
        var turn = Assert.IsType<RotateTransform>(parts[0].RenderTransform);
        Assert.Equal((string)ellipse.Attribute("transform")!, string.Create(CultureInfo.InvariantCulture, $"rotate({turn.Angle} {turn.CenterX} {turn.CenterY})"));

        // the wings and the fuselage, less the mask's canopy and cut lines, as the file has them
        string[] body = [.. svg.Elements(Svg + "g").Descendants(Svg + "path").Select(p => (string)p.Attribute("d")!)];
        string[] cuts = [.. svg.Descendants(Svg + "mask").Descendants(Svg + "path").Select(p => (string)p.Attribute("d")!)];
        Assert.Equal([PjMark.ShipParts[1].Data, PjMark.ShipParts[3].Data], body);
        Assert.Equal([PjMark.ShipParts[5].Data, PjMark.MonoCuts], cuts);
        var ship = Assert.IsType<CombinedGeometry>(parts[1].Data);
        Assert.Equal(GeometryCombineMode.Exclude, ship.GeometryCombineMode);
        Assert.False(parts[1].Data.FillContains(new Point(23, 0)));    // inside the canopy: cut out
        Assert.True(parts[1].Data.FillContains(new Point(-30, 0)));    // inside the fuselage
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BothHaveTheTileSkyRimSurfaceGlowRingAndCraft(bool still) => Sta.Run(() =>
    {
        PjMark m = InColour(still);
        Assert.Equal(PjMark.GridSize, m.Root.Width);
        Assert.Equal(PjMark.GridSize, m.Root.Height);
        Assert.Equal(7, m.Root.Children.Count);                    // tile, sky, rim, surface, glow, ring, craft
        Assert.Same(m.Sky, m.Root.Children[1]);
        Assert.Same(m.Glow, m.Root.Children[4]);
        Assert.Equal(0, m.Glow.Opacity);                           // no glow until the craft comes through
    });

    [Fact]
    public void TheTileAndRimAreMarkSvgs() => Sta.Run(() =>
    {
        PjMark m = InColour(still: true);
        XElement[] rects = [.. MarkSvg().Elements(Svg + "rect")];
        XElement tile = rects[0];
        XElement rim = rects[1];
        var tileShape = (Rectangle)m.Root.Children[0];
        Assert.Equal((Num(tile, "x"), Num(tile, "y"), Num(tile, "width"), Num(tile, "height"), Num(tile, "rx")),
            (Canvas.GetLeft(tileShape), Canvas.GetTop(tileShape), tileShape.Width, tileShape.Height, tileShape.RadiusX));
        Assert.Equal(PjMark.Hex((string)tile.Attribute("fill")!), ((SolidColorBrush)tileShape.Fill).Color);
        var rimShape = (Rectangle)m.Root.Children[2];
        Assert.Equal((Num(rim, "x"), Num(rim, "y"), Num(rim, "width"), Num(rim, "height"), Num(rim, "rx"), Num(rim, "stroke-width")),
            (Canvas.GetLeft(rimShape), Canvas.GetTop(rimShape), rimShape.Width, rimShape.Height, rimShape.RadiusX, rimShape.StrokeThickness));
        Assert.Null(rimShape.Fill);
    });

    [Theory]
    [InlineData(Sgc.Shell.Design.BrandMode.Light)]
    [InlineData(Sgc.Shell.Design.BrandMode.Dark)]
    [InlineData(Sgc.Shell.Design.BrandMode.HighContrast)]
    public void TheRimIsTheFamilysHeaderRimToken(Sgc.Shell.Design.BrandMode mode) => Sta.Run(() =>
    {
        // the coloured mark's rim is the Brand.HeaderRim token in every set: mark.svg's own grey in light and dark, and Windows' text colour in high contrast until the one-colour mark is drawn in its place
        PjMark m = InColour(still: true);
        Border scope = new() { Child = m.Root };
        Sgc.Shell.Design.BrandTheme.Use(scope, mode);
        var rimShape = (Rectangle)m.Root.Children[2];
        Color token = ((SolidColorBrush)Sgc.Shell.Design.BrandTheme.Tokens(mode)["Brand.HeaderRim"]).Color;
        Assert.Equal(token, ((SolidColorBrush)rimShape.Stroke).Color);
        if (mode != Sgc.Shell.Design.BrandMode.HighContrast)
        {
            XElement rim = MarkSvg().Elements(Svg + "rect").ElementAt(1);
            Assert.Equal(PjMark.Hex((string)rim.Attribute("stroke")!), token);   // the token is the mark's own rim colour
        }
        else
        {
            Assert.Equal(SystemColors.WindowTextColor, token);
        }
    });

    [Fact]
    public void TheStillMarkIsMarkSvgWithNoStoryboardAndFiveStars() => Sta.Run(() =>
    {
        PjMark m = InColour(still: true);
        Assert.Null(m.Story);
        Assert.Null(m.Cycle);
        Assert.True(m.IsStill);
        Assert.Null(m.Sky.Clip);                                   // as in mark.svg: the stars are drawn as they are
        XElement[] circles = [.. MarkSvg().Elements(Svg + "g").First(g => g.Elements(Svg + "circle").Any()).Elements(Svg + "circle")];
        Assert.Equal(PjMark.StillStars, circles.Length);
        Assert.Equal(circles.Length, m.Sky.Children.Count);
        for (int i = 0; i < circles.Length; i++)
        {
            var star = (Ellipse)m.Sky.Children[i];
            Assert.Equal(Num(circles[i], "cx"), Canvas.GetLeft(star) + (star.Width / 2), 6);
            Assert.Equal(Num(circles[i], "cy"), Canvas.GetTop(star) + (star.Height / 2), 6);
            Assert.Equal(2 * Num(circles[i], "r"), star.Width, 6);
            Assert.Equal(Num(circles[i], "fill-opacity"), ((SolidColorBrush)star.Fill).Opacity, 6);
            Assert.Equal(PjMark.Hex("#A3A9AF"), ((SolidColorBrush)star.Fill).Color);
        }
        m.SetShown(true);                                          // nothing to move
        Assert.False(m.IsMoving);
        m.Stop();
    });

    [Fact]
    public void TheRingIsMarkSvgsRingWithItsSurfaceTurned45Degrees() => Sta.Run(() =>
    {
        PjMark m = InColour(still: true);
        XElement[] ellipses = [.. MarkSvg().Elements(Svg + "ellipse")];
        XElement surface = ellipses.Single(e => e.Attribute("id") is null);
        XElement ring = ellipses.Single(e => (string?)e.Attribute("id") == "ring");
        var surfaceShape = (Path)m.Root.Children[3];
        var ringShape = (Path)m.Root.Children[5];
        foreach ((XElement svg, Path shape) in new[] { (surface, surfaceShape), (ring, ringShape) })
        {
            var data = (EllipseGeometry)shape.Data;
            Assert.Equal((Num(svg, "cx"), Num(svg, "cy"), Num(svg, "rx"), Num(svg, "ry")), (data.Center.X, data.Center.Y, data.RadiusX, data.RadiusY));
            var turn = (RotateTransform)shape.RenderTransform;
            Assert.Equal((45.0, Num(svg, "cx"), Num(svg, "cy")), (turn.Angle, turn.CenterX, turn.CenterY));
        }
        Assert.Equal(Num(ring, "stroke-width"), ringShape.StrokeThickness);
        Assert.Null(ringShape.Fill);
        Assert.Equal(PjMark.Hex("#338CED"), ((SolidColorBrush)surfaceShape.Fill).Color);
        Assert.Equal(Num(surface, "fill-opacity"), surfaceShape.Fill.Opacity, 6);
        // the ring is one blue all round (issue #80): a plain brush of mark.svg's own stroke colour, in both
        Assert.Equal("#338CED", (string)ring.Attribute("stroke")!);
        var stroke = Assert.IsType<SolidColorBrush>(ringShape.Stroke);
        Assert.Equal(PjMark.Hex((string)ring.Attribute("stroke")!), stroke.Color);
        Assert.Equal(1.0, stroke.Opacity, 6);
    });

    private static readonly string[] FillAndStroke = ["fill", "stroke"];

    [Fact]
    public void TheRingHasNoOrangeAndNoGradientInMarkSvgOrInTheDrawing() => Sta.Run(() =>
    {
        // issue #80: a ring that went blue to orange read as split. Orange stays only in the craft's engine glow.
        XElement svg = MarkSvg();
        Assert.Empty(svg.Descendants(Svg + "linearGradient"));
        Assert.Empty(svg.Descendants(Svg + "radialGradient"));
        Assert.DoesNotContain("url(#bo)", svg.ToString(), StringComparison.Ordinal);
        foreach (XElement e in svg.Elements(Svg + "ellipse"))
        {
            foreach (string attribute in FillAndStroke)
            {
                string? colour = (string?)e.Attribute(attribute);
                Assert.True(colour is null || colour is "none" or "#338CED", $"the ring's {attribute} is {colour}, not the one blue");
            }
        }
        // the orange in the whole of mark.svg is the engine glow's path, and nothing else
        XElement[] orange = [.. svg.Descendants().Where(e => ((string?)e.Attribute("fill") ?? string.Empty).Equals("#E76624", StringComparison.OrdinalIgnoreCase)
            || ((string?)e.Attribute("stroke") ?? string.Empty).Equals("#E76624", StringComparison.OrdinalIgnoreCase))];
        Assert.Single(orange);
        Assert.Equal(PjMark.ShipParts[0].Data, (string)orange[0].Attribute("d")!);
        // in the drawing: the ring's stroke and the surface's fill are the blue (the surface at its 28%), and the only orange shape is the glow
        PjMark m = InColour(still: true);
        var ringShape = (Path)m.Root.Children[5];
        var surfaceShape = (Path)m.Root.Children[3];
        Assert.IsNotType<LinearGradientBrush>(ringShape.Stroke);
        Assert.Equal(PjMark.Hex("#338CED"), ((SolidColorBrush)ringShape.Stroke).Color);
        Color orangeColour = PjMark.Hex("#E76624");
        bool IsOrange(Brush? b) => b is SolidColorBrush s && s.Color == orangeColour;
        Assert.False(IsOrange(ringShape.Stroke) || IsOrange(ringShape.Fill) || IsOrange(surfaceShape.Fill) || IsOrange(surfaceShape.Stroke));
        Assert.False(IsOrange(m.Glow.Fill) || IsOrange(m.Glow.Stroke));
        Assert.DoesNotContain(m.Root.Children.OfType<Path>().Where(p => ReferenceEquals(p, ringShape) || ReferenceEquals(p, surfaceShape) || ReferenceEquals(p, m.Glow)),
            p => p.Stroke is GradientBrush || p.Fill is GradientBrush);
        Assert.Single(PjMark.ShipParts, part => part.Colour == "#E76624");   // the engine glow, the only orange part of the craft
        Assert.Equal("#E76624", PjMark.ShipParts[0].Colour);
    });

    [Fact]
    public void TheDrawnRingIsTheSameBlueAllRoundItsWall() => Sta.Run(() =>
    {
        // rendered, not only read from the brush: twelve points round the middle of the ring's wall are all #338CED (the ring was blue at one end and orange at the other)
        PjMark m = InColour(still: true);
        m.Root.Measure(new Size(256, 256));
        m.Root.Arrange(new Rect(0, 0, 256, 256));
        m.Root.UpdateLayout();
        RenderTargetBitmap drawn = new(256, 256, 96, 96, PixelFormats.Pbgra32);
        drawn.Render(m.Root);
        byte[] px = new byte[256 * 256 * 4];
        drawn.CopyPixels(px, 256 * 4, 0);
        double turn = Math.PI / 4;
        for (int k = 0; k < 12; k++)
        {
            double t = k * Math.PI / 6;
            double lx = 50 * Math.Cos(t), ly = 20 * Math.Sin(t);   // on the wall's centre line, in the ring's own frame
            int x = (int)Math.Round(80 + (lx * Math.Cos(turn)) - (ly * Math.Sin(turn)));
            int y = (int)Math.Round(154 + (lx * Math.Sin(turn)) + (ly * Math.Cos(turn)));
            int i = ((y * 256) + x) * 4;
            Assert.True(Math.Abs(px[i + 2] - 0x33) <= 6 && Math.Abs(px[i + 1] - 0x8C) <= 6 && Math.Abs(px[i] - 0xED) <= 6,
                $"the wall at ({x},{y}) is #{px[i + 2]:X2}{px[i + 1]:X2}{px[i]:X2}, not #338CED");
        }
    });

    [Fact]
    public void TheCraftIsMarkSvgsShipPartForPartClippedToTheFarSideOfTheRing() => Sta.Run(() =>
    {
        PjMark m = InColour(still: true);
        XElement far = MarkSvg().Descendants(Svg + "clipPath").Single(c => (string?)c.Attribute("id") == "pj-far");
        Assert.Equal(PjMark.FarSide, (string)far.Element(Svg + "path")!.Attribute("d")!);
        var hull = (Canvas)m.Root.Children[6];
        Assert.NotNull(hull.Clip);
        Assert.Equal(Geometry.Parse(PjMark.FarSide).Bounds, hull.Clip.Bounds);
        var craft = (Canvas)hull.Children[0];
        Assert.Same(craft, m.Craft);
        var body = (Canvas)craft.Children[0];
        XElement group = MarkSvg().Descendants(Svg + "g").Single(g => ((string?)g.Attribute("transform") ?? "").StartsWith("translate(139.4", StringComparison.Ordinal));
        Assert.Equal("translate(139.4 94.6) rotate(-45)", (string)group.Attribute("transform")!);
        var place = (TransformGroup)body.RenderTransform;
        Assert.Equal(-45, ((RotateTransform)place.Children[0]).Angle);
        Assert.Equal((139.4, 94.6), (((TranslateTransform)place.Children[1]).X, ((TranslateTransform)place.Children[1]).Y));
        // the ship is six paths and nothing else: engine glow, wings, leading edges, fuselage, nozzle, canopy
        XElement[] paths = [.. group.Elements(Svg + "path")];
        Assert.Equal(6, paths.Length);
        Assert.All(group.Elements(), e => Assert.Equal(Svg + "path", e.Name));
        Assert.Equal(paths.Length, body.Children.Count);
        Assert.Equal(paths.Length, PjMark.ShipParts.Length);
        for (int i = 0; i < paths.Length; i++)
        {
            var shape = (Path)body.Children[i];
            Assert.Equal((string)paths[i].Attribute("d")!, PjMark.ShipParts[i].Data);
            Geometry want = Geometry.Parse((string)paths[i].Attribute("d")!);
            Assert.Equal(want.Bounds, shape.Data.Bounds);
            Assert.Equal(want.GetArea(), shape.Data.GetArea(), 6);
            Assert.Equal(PjMark.Hex((string)paths[i].Attribute("fill")!), ((SolidColorBrush)shape.Fill).Color);
        }
        // the ship's own outline: a pointed nose at +56, a square tail at -44, wings out to +-36 and an engine glow to -50.5
        Rect outline = Geometry.Combine(Geometry.Parse(PjMark.ShipParts[3].Data), Geometry.Parse(PjMark.ShipParts[1].Data), GeometryCombineMode.Union, null).Bounds;
        Assert.Equal(new Rect(-44, -36, 100, 72), outline);
        Assert.Equal(-50.5, Geometry.Parse(PjMark.ShipParts[0].Data).Bounds.Left, 6);   // the glow curves out to -50.5 (its control point is at -52)
    });

    [Fact]
    public void TheStillMarkLooksLikeTheAppIcon() => Sta.Run(() =>
    {
        // the same picture as the 256 pixel icon Edge drew from mark.svg: a few edge pixels differ by anti-aliasing, nothing else
        PjMark m = InColour(still: true);
        m.Root.Measure(new Size(256, 256));
        m.Root.Arrange(new Rect(0, 0, 256, 256));
        m.Root.UpdateLayout();
        RenderTargetBitmap drawn = new(256, 256, 96, 96, PixelFormats.Pbgra32);
        drawn.Render(m.Root);
        BitmapImage file = new();
        file.BeginInit();
        file.UriSource = new Uri(Repo.File("assets/logo-pj/png/icon-256.png"));
        file.CacheOption = BitmapCacheOption.OnLoad;
        file.EndInit();
        FormatConvertedBitmap icon = new(file, PixelFormats.Pbgra32, null, 0);
        byte[] a = new byte[256 * 256 * 4];
        byte[] b = new byte[256 * 256 * 4];
        drawn.CopyPixels(a, 256 * 4, 0);
        icon.CopyPixels(b, 256 * 4, 0);
        int different = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            if (Enumerable.Range(0, 4).Any(k => Math.Abs(a[i + k] - b[i + k]) > 48)) { different++; }
        }
        Assert.True(different < 256 * 256 * 0.01, $"{different} of {256 * 256} pixels differ from icon-256.png");
    });

    [Fact]
    public void MovingHasTenFlakesFallingBehindTheRingAndInsideTheTile() => Sta.Run(() =>
    {
        PjMark m = InColour(still: false);
        Assert.False(m.IsStill);
        Assert.Equal(10, m.Sky.Children.Count);
        Assert.NotNull(m.Story);
        Assert.NotNull(m.Cycle);
        Assert.NotNull(m.Sky.Clip);
        Rect inside = m.Sky.Clip.Bounds;
        Assert.Equal(new Rect(18, 18, 220, 220), inside);          // never outside the tile's rim
        Assert.False(m.Sky.Clip.FillContains(new Point(80, 154))); // nor through the ring's surface
        Assert.False(m.Sky.Clip.FillContains(new Point(95, 169)));
        Assert.True(m.Sky.Clip.FillContains(new Point(150, 60)));
        Assert.True(m.Sky.Clip.FillContains(new Point(200, 200)));
        Assert.False(m.Sky.Clip.FillContains(new Point(19, 19)));  // the tile's rounded corner
        Assert.False(m.IsMoving);                                  // nothing moves until it is shown
        Assert.False(Animated(m));
    });

    [Fact]
    public void TheFlakesAreBuildAnimatedPs1sSnow() => Sta.Run(() =>
    {
        // the table in the script that moves the README's lockup, number for number
        string script = File.ReadAllText(Repo.File("assets/logo-pj/build-animated.ps1"));
        Match table = Regex.Match(script, @"\$flakes = @\((?<rows>.*?)\)\r?\n\$top", RegexOptions.Singleline);
        Assert.True(table.Success);
        double[][] rows = [.. Regex.Matches(table.Groups["rows"].Value, @"@\(([^)]*)\)").Select(r => r.Groups[1].Value.Split(',').Select(v => double.Parse(v.Trim(), CultureInfo.InvariantCulture)).ToArray())];
        Assert.Equal(PjMark.Flakes.Count, rows.Length);
        for (int i = 0; i < rows.Length; i++)
        {
            PjMark.Flake f = PjMark.Flakes[i];
            Assert.Equal(rows[i], new[] { f.X, f.Y, f.Radius, f.StillOpacity, f.SnowOpacity, f.FallSeconds, f.Sway, f.SwayCycle });
        }
        Assert.Contains($"$top = {PjMark.Top:0}; $bottom = {PjMark.Bottom:0}", script, StringComparison.Ordinal);
        // and the five that are stars in mark.svg are the first five
        XElement[] circles = [.. MarkSvg().Elements(Svg + "g").First(g => g.Elements(Svg + "circle").Any()).Elements(Svg + "circle")];
        for (int i = 0; i < PjMark.StillStars; i++)
        {
            Assert.Equal((Num(circles[i], "cx"), Num(circles[i], "cy"), Num(circles[i], "r"), Num(circles[i], "fill-opacity")),
                (PjMark.Flakes[i].X, PjMark.Flakes[i].Y, PjMark.Flakes[i].Radius, PjMark.Flakes[i].StillOpacity));
        }
    });

    [Fact]
    public void StoryboardRunsAtTheFrameRateOfChappaaiMarkAndNeverAnimatesMoreThanItDoes() => Sta.Run(() =>
    {
        // as cheap to draw as Chappa'ai's: the same 20 frames a second, and fewer things moving each frame. Chappa'ai's mark is another app's code, so what it
        // does is written here as numbers (Chappa'ai's own tests pin the same ones: 20 frames a second, a 12 second cycle, 35 things moving each frame)
        const int ChappaaiFrameRate = 20, ChappaaiThingsMoving = 35;
        PjMark m = InColour(still: false);
        Assert.Equal(ChappaaiFrameRate, PjMark.FrameRate);
        Assert.Equal(20, Timeline.GetDesiredFrameRate(m.Story!));
        Assert.Equal(TimeSpan.FromSeconds(12), PjMark.CycleLength);
        int Count(Storyboard s) => s.Children.Sum(t => t is ParallelTimeline p ? p.Children.Count : 1);
        Assert.Equal((10 * 2) + 3, Count(m.Story!));               // a fall and a sway for each flake, the craft's two ways, the glow
        Assert.True(Count(m.Story!) < ChappaaiThingsMoving);
        Assert.Equal(21, m.Story!.Children.Count);
        foreach (Timeline t in m.Story.Children.Take(20).Concat(m.Cycle!.Children)) { Assert.NotNull(Storyboard.GetTarget(t)); }
    });

    [Fact]
    public void TheSnowMovesUnderHalfAPixelAFrameAndOnlyTheCraftIsFaster() => Sta.Run(() =>
    {
        double fastestFlake = PjMark.Flakes.Max(f => (PjMark.Bottom - PjMark.Top) / f.FallSeconds);     // grid units a second
        double perFrame = fastestFlake * 96 / PjMark.GridSize / PjMark.FrameRate;                        // at the About banner's 96 px
        Assert.True(perFrame < 0.5, perFrame.ToString(CultureInfo.InvariantCulture));
        double largest = perFrame * 2.25;                                                                // Windows' largest text size draws the banner's mark 2.25 times as large
        Assert.True(largest < 0.7, largest.ToString(CultureInfo.InvariantCulture));
        PjMark m = InColour(still: false);
        (double At, double Value)[] x = Frames((DoubleAnimationUsingKeyFrames)m.Cycle!.Children[0]);
        Assert.True(Math.Abs(x[2].Value - x[1].Value) / (x[2].At - x[1].At) > fastestFlake);             // the craft's glide, on average
    });

    [Fact]
    public void EveryFlakeFallsFromAboveTheTileToBelowItAndBeginsWhereMarkSvgHasIt() => Sta.Run(() =>
    {
        PjMark m = InColour(still: false);
        TimelineCollection all = m.Story!.Children;
        for (int i = 0; i < 10; i++)
        {
            PjMark.Flake f = PjMark.Flakes[i];
            var fall = (DoubleAnimation)all[2 * i];
            var sway = (DoubleAnimation)all[(2 * i) + 1];
            Assert.Equal(PjMark.Top - f.Y, fall.From!.Value, 6);    // from above the tile
            Assert.Equal(PjMark.Bottom - f.Y, fall.To!.Value, 6);   // to below it, where it wraps out of sight
            Assert.Equal(f.FallSeconds, fall.Duration.TimeSpan.TotalSeconds, 6);
            Assert.Equal(RepeatBehavior.Forever, fall.RepeatBehavior);
            double progress = -fall.BeginTime!.Value.TotalSeconds / f.FallSeconds;
            Assert.Equal(0, fall.From.Value + ((fall.To.Value - fall.From.Value) * progress), 4);   // at time zero it is where the still has it
            // mid-swing at time zero, each other flake swinging the other way first
            double half = f.SwayCycle / 2;
            Assert.Equal(half, sway.Duration.TimeSpan.TotalSeconds, 6);
            Assert.True(sway.AutoReverse);
            Assert.IsType<SineEase>(sway.EasingFunction);
            double into = -sway.BeginTime!.Value.TotalSeconds;
            Assert.Equal(i % 2, (int)(into / half) % 2);            // the pass it begins in: forward, or back for every other one
            Assert.Equal(0.5, (into % half) / half, 6);             // half way through it: no sway yet
            Assert.Equal(-f.Sway, sway.From!.Value, 6);
            Assert.Equal(f.Sway, sway.To!.Value, 6);
        }
    });

    [Fact]
    public void FlakesAreSnowColouredAndTheSkyIsUnderTheRingAndTheCraft() => Sta.Run(() =>
    {
        PjMark m = InColour(still: false);
        Assert.Equal(PjMark.Hex("#E6EAEE"), ((SolidColorBrush)((Ellipse)((Canvas)((Canvas)m.Sky.Children[0]).Children[0]).Children[0]).Fill).Color);
        Assert.All(PjMark.Flakes, f => Assert.InRange(f.SnowOpacity, 0.3, 0.9));
        Assert.True(m.Root.Children.IndexOf(m.Sky) < m.Root.Children.IndexOf(m.Glow));   // the sky is under the ring and the craft
    });

    [Fact]
    public void TheCraftRestsFor7SecondsGlidesOffInTheNextTwoSlidesOutAndRestsAgainEvery12() => Sta.Run(() =>
    {
        PjMark m = InColour(still: false);
        Assert.Equal(TimeSpan.FromSeconds(12), m.Cycle!.Duration.TimeSpan);
        Assert.Equal(RepeatBehavior.Forever, m.Cycle.RepeatBehavior);
        double k = Math.Sqrt(0.5);
        (double At, double Value)[] x = Frames((DoubleAnimationUsingKeyFrames)m.Cycle.Children[0]);
        (double At, double Value)[] y = Frames((DoubleAnimationUsingKeyFrames)m.Cycle.Children[1]);
        Assert.Equal([0.0, 7, 8.8, 9, 9.5, 11, 12], x.Select(f => f.At).ToArray());
        Assert.Equal(x.Select(f => f.At), y.Select(f => f.At));
        double[] along = [0, 0, PjMark.Ahead, PjMark.Behind, PjMark.Behind, 0, 0];
        for (int i = 0; i < along.Length; i++)
        {
            Assert.Equal(along[i] * k, x[i].Value, 6);              // across by d * sqrt(.5) ...
            Assert.Equal(-along[i] * k, y[i].Value, 6);             // ... and as much up: along the 45 degree path to the top-right
        }
        Assert.Equal(0, x[0].Value);                                // at rest where mark.svg has it at time zero
        Assert.Equal(x[0].Value, x[^1].Value);                      // and the cycle joins up with itself
        Assert.Equal(0, y[0].Value);
        var frames = (DoubleAnimationUsingKeyFrames)m.Cycle.Children[0];
        Assert.IsType<DiscreteDoubleKeyFrame>(frames.KeyFrames[3]); // gone under the rim: jumps to behind the ring where nothing shows
        Assert.IsType<SplineDoubleKeyFrame>(frames.KeyFrames[2]);   // eases in as it leaves
        Assert.IsType<SplineDoubleKeyFrame>(frames.KeyFrames[5]);   // and to a stop as it arrives
    });

    [Fact]
    public void TheCraftIsHiddenAtBothEndsOfItsGlideAndWholeAtRest() => Sta.Run(() =>
    {
        // build-animated.ps1's claims, checked on the real clip: past the rim at +158, behind the ring's plane at -142, whole at rest
        PjMark m = InColour(still: false);
        Geometry clip = ((Canvas)m.Root.Children[6]).Clip;
        Geometry hull = Ship();
        double Shown(double d)
        {
            double k = Math.Sqrt(0.5);
            return Geometry.Combine(clip, Combine(hull, d * k, -d * k), GeometryCombineMode.Intersect, null).GetArea();
        }
        double whole = Combine(hull, 0, 0).GetArea();
        Assert.InRange(whole, 3200, 3330);   // the ship is about 3265 square units: fuselage, wings, glow
        Assert.Equal(whole, Shown(0), 0);                           // at rest: all of it shows
        Assert.True(Shown(PjMark.Ahead) < 1, Shown(PjMark.Ahead).ToString(CultureInfo.InvariantCulture));    // past the rim: none
        Assert.True(Shown(PjMark.Behind) < 1, Shown(PjMark.Behind).ToString(CultureInfo.InvariantCulture));  // behind the ring: none
        Assert.True(Shown(-60) is > 0 and var part && part < whole);   // part way through the ring's plane: only part of it
    });

    /// <summary>The whole ship, every part of it (they overlap), in its own frame.</summary>
    private static Geometry Ship()
    {
        Geometry all = Geometry.Empty;
        foreach ((string data, _) in PjMark.ShipParts) { all = Geometry.Combine(all, Geometry.Parse(data), GeometryCombineMode.Union, null); }
        return all;
    }

    private static PathGeometry Combine(Geometry hull, double dx, double dy)
    {
        TransformGroup place = new();
        place.Children.Add(new RotateTransform(-45));
        place.Children.Add(new TranslateTransform(139.4 + dx, 94.6 + dy));
        Geometry placed = hull.Clone();
        placed.Transform = place;
        return placed.GetFlattenedPathGeometry();
    }

    [Fact]
    public void TheSurfaceBrightensOnlyWhileTheCraftComesThroughAndNeverMoreThanAThirdOfFull() => Sta.Run(() =>
    {
        PjMark m = InColour(still: false);
        (double At, double Value)[] glow = Frames((DoubleAnimationUsingKeyFrames)m.Cycle!.Children[2]);
        Assert.Equal([0.0, 9.35, 9.8, 11.3, 12], glow.Select(f => f.At).ToArray());
        Assert.Equal([0.0, 0, 0.3, 0, 0], glow.Select(f => f.Value).ToArray());
        Assert.Same(m.Glow, Storyboard.GetTarget(m.Cycle.Children[2]));
        // it peaks as the craft crosses the surface: the craft is at its slide-out between 9.5 and 11
        Assert.InRange(glow[2].At, 9.5, 11);
        Assert.Equal(PjMark.Hex("#8CC2FA"), ((SolidColorBrush)m.Glow.Fill).Color);
    });

    [Fact]
    public void BeginsOnlyOnceShownAndStopsForGood() => Sta.Run(() =>
    {
        PjMark m = InColour(still: false);
        m.SetShown(false);
        Assert.False(m.IsMoving);                                  // never begun while hidden
        m.SetShown(true);
        Assert.True(m.IsMoving);
        m.SetShown(false);
        m.SetShown(true);
        Assert.True(m.IsMoving);
        m.Stop();
        Assert.False(m.IsMoving);
        m.Stop();                                                   // a second close does no harm
    });

    [Fact]
    public void PrefersStillAnswersWithoutThrowing() => Sta.Run(() => _ = PjMark.PrefersStill());
}
