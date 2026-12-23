// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's mark drawn in WPF, on assets\logo-pj\mark.svg's 256 by 256 grid: still, or in its slow snowfall,
/// as assets\logo-pj\build-animated.ps1 moves it in the README's lockup.
/// </summary>
/// <remarks>
/// Moving, the snow falls slowly behind the ring, each flake with its own sway, never in front of the ring's surface and never
/// outside the tile. Every 12 s the craft (a small winged ship with a pointed nose, a dark canopy, two swept wings with slate
/// leading edges and an orange engine glow: mark.svg's) glides off towards the top-right, under the tile's rim, and after a short
/// pause the next slides out of the ring (its surface brightening as it comes through) and rests. The ring, the tile and the rim never move.
/// Only transforms and opacities are animated, at 20 frames a second, and nothing at all while the mark is hidden.
/// In Windows' high contrast the mark is assets\logo-pj\mark-mono.svg's instead: the ring and the craft in Windows' text colour, still.
/// </remarks>
public sealed class PuddleJumperMark
{
    /// <summary>
    /// The frames a second the moving mark asks for, as in Chappa'ai's. The snow moves under half a pixel a frame at the About
    /// banner's 96 px (and under 0.7 of one at Windows' largest text size, 225%, where the banner draws the mark 2.25 times
    /// as large); only the craft moves faster, a few pixels a frame, and only for under two seconds in twelve. More frames
    /// would add little anyone could see, and each frame costs about the same whatever moves in it.
    /// </summary>
    public const int FrameRate = 20;

    /// <summary>The far side of the ring's plane (mark.svg's pj-far): a craft behind the plane is hidden, never over the ring's near half.</summary>
    internal const string FarSide = "M-40 34 L200 274 L340 -106 Z";

    /// <summary>The width and height of the mark's grid, as in mark.svg.</summary>
    public const double GridSize = 256;

    /// <summary>How often the craft glides off and the next comes through.</summary>
    public static readonly TimeSpan CycleLength = TimeSpan.FromSeconds(12);

    // x, y, radius, still opacity, snowing opacity, fall period (s), sway (units either side), sway cycle (s).
    // The first five are mark.svg's stars; the rest show only while snowing. Taken from build-animated.ps1's table.
    internal static readonly IReadOnlyList<Flake> Flakes =
    [
        new(54, 60, 2.6, .75, .85, 15.0, 5.0, 13.0), new(122, 34, 1.6, .45, .7, 21.0, 4.0, 11.0), new(36, 214, 1.4, .35, .65, 23.5, 4.5, 14.0),
        new(222, 128, 1.4, .35, .65, 22.5, 4.0, 12.0), new(140, 222, 2.0, .55, .8, 18.0, 5.5, 15.0),
        new(80, 150, 1.5, .7, .7, 24.5, 4.5, 12.5), new(100, 92, 1.8, .75, .75, 19.5, 5.0, 16.0), new(166, 40, 1.4, .65, .65, 25.0, 4.0, 13.5),
        new(192, 186, 2.0, .8, .8, 17.0, 6.0, 14.5), new(206, 70, 1.6, .7, .7, 20.0, 4.5, 11.5),
    ];

    /// <summary>How many of <see cref="Flakes"/> the still mark shows: mark.svg's own stars.</summary>
    internal const int StillStars = 5;

    /// <summary>A flake falls from this y to <see cref="Bottom"/>, both outside the tile's inside edge, so it wraps out of sight.</summary>
    internal const double Top = 6;

    /// <summary>Where a flake wraps (see <see cref="Top"/>).</summary>
    internal const double Bottom = 250;

    /// <summary>How far, along the craft's path to the top-right, it starts and ends its glide (grid units from where it rests).</summary>
    internal const double Behind = -142;

    /// <summary>How far past its resting place, along the same path, the craft has glided when it is under the rim.</summary>
    internal const double Ahead = 158;

    // A new PropertyPath per use, not a shared static one: Storyboard.Begin briefly keeps its target in the path,
    // so two UI threads starting marks at once would clash.
    private static PropertyPath TranslateX => new("(0).(1)", UIElement.RenderTransformProperty, TranslateTransform.XProperty);
    private static PropertyPath TranslateY => new("(0).(1)", UIElement.RenderTransformProperty, TranslateTransform.YProperty);
    private static PropertyPath OpacityPath => new(UIElement.OpacityProperty);

    private PuddleJumperMark(Canvas root, Canvas sky, Canvas craft, Path glow, ParallelTimeline? cycle, Storyboard? story)
    {
        Root = root;
        Sky = sky;
        Craft = craft;
        Glow = glow;
        Cycle = cycle;
        Story = story;
    }

    /// <summary>The mark: a 256 by 256 canvas, to be put in a <see cref="MarkView"/>.</summary>
    public Canvas Root { get; }

    /// <summary>The storyboard that moves it, or null for the still mark.</summary>
    public Storyboard? Story { get; }

    /// <summary>True for the still mark.</summary>
    public bool IsStill => Story is null;

    /// <summary>True while the storyboard runs: from when the mark is shown until it is hidden or stopped.</summary>
    public bool IsMoving { get; private set; }

    /// <summary>Where in its cycles the storyboard was when last hidden, so showing it again carries on from there.</summary>
    internal TimeSpan StoppedAt { get; private set; }

    /// <summary>The stars or snow, clipped to the tile, under the ring.</summary>
    internal Canvas Sky { get; }

    /// <summary>The craft's own canvas, which glides.</summary>
    internal Canvas Craft { get; }

    /// <summary>The ring's surface glow, brightened as the craft comes through.</summary>
    internal Path Glow { get; }

    /// <summary>The 12 s cycle of the craft and the glow, or null when still.</summary>
    internal ParallelTimeline? Cycle { get; }

    /// <summary>True when Windows' animation effects are off, over Remote Desktop, or without hardware drawing: the mark is then still.</summary>
    public static bool PrefersStill() => MotionPreference.PrefersStill();

    /// <summary>Builds the mark, moving or still. In high contrast it is the one-colour mark, which is always still.</summary>
    public static PuddleJumperMark Create(bool still)
    {
        if (Contrast.IsHigh) { return OneColour(); }
        Canvas root = NewCanvas();
        root.Children.Add(Tile(16, 16, 224, 224, 52, Brush("#1E2227")));
        Canvas sky = NewCanvas();   // the snow, clipped inside the tile's rim (and, moving, round the ring's surface), under the ring
        root.Children.Add(sky);
        Rectangle rim = Tile(17, 17, 222, 222, 51, null);
        // The rim is the family's Brand.HeaderRim token: the mark's own dark grey (#2B3037) in light and dark, and Windows' text colour should high contrast come on
        // before a window has drawn its mark again, so the dark tile still has an edge. A reference to the token, not the brush itself.
        rim.SetResourceReference(Shape.StrokeProperty, "Brand.HeaderRim");
        rim.StrokeThickness = 2;
        root.Children.Add(rim);

        root.Children.Add(Ring(44.5, 14.5, Brush("#338CED", .28), null, 0));
        Path glow = Ring(44.5, 14.5, Brush("#8CC2FA"), null, 0);   // the same shape, at no opacity until the craft comes through
        glow.Opacity = 0;
        root.Children.Add(glow);
        root.Children.Add(Ring(50, 20, null, Brush("#338CED"), 11));   // one blue all round: orange is only the craft's engine glow

        Canvas craft = new() { Width = GridSize, Height = GridSize };   // moves along its path, inside what clips it
        craft.RenderTransform = new TranslateTransform();
        craft.Children.Add(Hull());
        Canvas hull = NewCanvas();   // the clip stays where it is while the craft moves in it
        hull.Children.Add(craft);
        hull.Clip = Geo(FarSide);   // the far side of the ring's plane: a craft behind it is hidden
        root.Children.Add(hull);

        int count = still ? StillStars : Flakes.Count;
        Ellipse[] dots = new Ellipse[count];
        for (int i = 0; i < count; i++)
        {
            Flake f = Flakes[i];
            Ellipse e = new() { Width = 2 * f.Radius, Height = 2 * f.Radius };
            if (still) { e.Fill = Brush("#A3A9AF", f.StillOpacity); }
            else { e.Fill = Brush("#E6EAEE", f.SnowOpacity); }
            Canvas.SetLeft(e, f.X - f.Radius);
            Canvas.SetTop(e, f.Y - f.Radius);
            dots[i] = e;
        }
        if (still)
        {
            foreach (Ellipse e in dots) { sky.Children.Add(e); }
            return new PuddleJumperMark(root, sky, craft, glow, null, null);
        }

        // inside the tile's rim, and not through the ring's surface: a hole a little larger than the surface, under the ring's stroke
        sky.Clip = Frozen(new CombinedGeometry(
            GeometryCombineMode.Exclude,
            Frozen(new RectangleGeometry(new Rect(18, 18, 220, 220), 50, 50)),
            Frozen(new EllipseGeometry(new Point(80, 154), 46, 16) { Transform = Frozen(new RotateTransform(45, 80, 154)) })));
        hull.Clip = Frozen(new CombinedGeometry(   // and the craft passes under the rim, never over the background
            GeometryCombineMode.Intersect,
            Frozen(new RectangleGeometry(new Rect(18, 18, 220, 220), 50, 50)),
            Geo(FarSide)));

        Storyboard story = new();
        Timeline.SetDesiredFrameRate(story, FrameRate);
        for (int i = 0; i < count; i++)
        {
            Flake f = Flakes[i];
            // Each flake sits in two canvases: the outer falls, the inner sways, so each has one transform to animate.
            Canvas sway = new() { Width = GridSize, Height = GridSize, RenderTransform = new TranslateTransform() };
            Canvas fall = new() { Width = GridSize, Height = GridSize, RenderTransform = new TranslateTransform() };
            sway.Children.Add(dots[i]);
            fall.Children.Add(sway);
            sky.Children.Add(fall);
            double v = (Bottom - Top) / f.FallSeconds;
            // from just above the tile to just below it, linear, forever; it begins where mark.svg has it
            story.Children.Add(Aim(new DoubleAnimation(Top - f.Y, Bottom - f.Y, new Duration(Seconds(f.FallSeconds)))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = Seconds(-(f.Y - Top) / v),
            }, fall, TranslateY));
            // to and fro, mid-swing at the start (so where the still has it), every other flake swinging the other way first
            double half = f.SwayCycle / 2;
            story.Children.Add(Aim(new DoubleAnimation(-f.Sway, f.Sway, new Duration(Seconds(half)))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                AutoReverse = true,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                BeginTime = Seconds(i % 2 == 1 ? -3 * half / 2 : -half / 2),
            }, sway, TranslateX));
        }

        // The craft's 12 s: at rest from 0 to 7, gliding off (easing in) to 8.8, gone under the rim, back behind the ring's plane
        // at 9, and from 9.5 sliding out (easing to a stop) to rest at 11. The surface brightens as it crosses (from 9.35, most at
        // 9.8) and is back by 11.3. A move of d along the path is d * sqrt(.5) across and as much up.
        ParallelTimeline cycle = new() { Duration = CycleLength, RepeatBehavior = RepeatBehavior.Forever };
        KeySpline glide = new(.45, 0, .8, .7);
        KeySpline arrive = new(.2, .7, .3, 1);
        cycle.Children.Add(Aim(Along(+1, glide, arrive), craft, TranslateX));
        cycle.Children.Add(Aim(Along(-1, glide, arrive), craft, TranslateY));
        DoubleAnimationUsingKeyFrames shine = new();
        KeySpline soft = new(.42, 0, .58, 1);
        shine.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(Seconds(0))));
        shine.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(Seconds(9.35))));
        shine.KeyFrames.Add(new SplineDoubleKeyFrame(.3, KeyTime.FromTimeSpan(Seconds(9.8)), soft));
        shine.KeyFrames.Add(new SplineDoubleKeyFrame(0, KeyTime.FromTimeSpan(Seconds(11.3)), soft));
        shine.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(Seconds(12))));
        cycle.Children.Add(Aim(shine, glow, OpacityPath));
        story.Children.Add(cycle);
        return new PuddleJumperMark(root, sky, craft, glow, cycle, story);
    }

    /// <summary>The cut lines behind each wing's leading edge in mark-mono.svg, in the ship's frame.</summary>
    internal const string MonoCuts = PuddleJumperCraft.Cuts;

    /// <summary>How much larger than mark-mono.svg draws them the ring and the craft are, to fill the room the tile takes in the colour mark.</summary>
    internal const double OneColourScale = 1.55;

    /// <summary>The craft in one colour: the wings and the fuselage, less the canopy and the cut lines.</summary>
    private static CombinedGeometry MonoShip() => Frozen(new CombinedGeometry(
        GeometryCombineMode.Exclude,
        Frozen(new CombinedGeometry(GeometryCombineMode.Union, Geo(PuddleJumperCraft.Wings), Geo(PuddleJumperCraft.Hull))),
        Frozen(new CombinedGeometry(GeometryCombineMode.Union, Geo(PuddleJumperCraft.Canopy), Geo(MonoCuts)))));

    /// <summary>The high contrast mark (mark-mono.svg): ring and craft only, in Brand.HeaderText by reference so they follow contrast theme changes.</summary>
    private static PuddleJumperMark OneColour()
    {
        Path ring = new()
        {
            Data = Frozen(new EllipseGeometry(new Point(72.93, 161.07), 48, 13)),
            RenderTransform = Frozen(new RotateTransform(45, 72.93, 161.07)),
            StrokeThickness = 6,
        };
        ring.SetResourceReference(Shape.StrokeProperty, "Brand.HeaderText");

        Path ship = new()
        {
            Data = MonoShip(),
            RenderTransform = Placed(),
        };
        ship.SetResourceReference(Shape.FillProperty, "Brand.HeaderText");

        // the two together span 34.7 to 179 across and 55 to 199.3 down: their middle goes to the grid's middle
        TransformGroup fill = new();
        fill.Children.Add(new TranslateTransform(-106.85, -127.15));
        fill.Children.Add(new ScaleTransform(OneColourScale, OneColourScale));
        fill.Children.Add(new TranslateTransform(GridSize / 2, GridSize / 2));
        Canvas art = NewCanvas();
        art.RenderTransform = Frozen(fill);
        art.Children.Add(ring);
        art.Children.Add(ship);

        Canvas root = NewCanvas();
        root.Children.Add(art);
        return new PuddleJumperMark(root, NewCanvas(), NewCanvas(), new Path(), null, null);   // no sky, gliding craft or glow: nothing moves
    }

    /// <summary>
    /// The mark for the family's title bar: the ring and the craft with no tile and no stars, as large as they fit, frozen. In high contrast it is one colour, Windows' text
    /// colour now. Made on the calling thread, so no window waits for another's.
    /// </summary>
    internal static ImageSource Image()
    {
        DrawingGroup art = new();
        if (Contrast.IsHigh)
        {
            SolidColorBrush ink = new(SystemColors.WindowTextColor);
            Pen line = new(ink, 6);
            art.Children.Add(new GeometryDrawing(null, line, new EllipseGeometry(new Point(72.93, 161.07), 48, 13, new RotateTransform(45, 72.93, 161.07))));
            art.Children.Add(new DrawingGroup { Transform = Placed(), Children = { new GeometryDrawing(ink, null, MonoShip()) } });
        }
        else
        {
            RotateTransform lean = new(45, 80, 154);
            art.Children.Add(new GeometryDrawing(Brush("#338CED", .28), null, new EllipseGeometry(new Point(80, 154), 44.5, 14.5, lean)));
            art.Children.Add(new GeometryDrawing(null, new Pen(Brush("#338CED"), 11), new EllipseGeometry(new Point(80, 154), 50, 20, lean)));
            DrawingGroup ship = new() { Transform = Placed() };
            foreach ((string data, string colour) in ShipParts) { ship.Children.Add(new GeometryDrawing(Brush(colour), null, Geo(data))); }
            art.Children.Add(ship);
        }
        // a square about them, so the bar's 16 by 16 shows them in their own shape
        Rect box = art.Bounds;
        double side = Math.Max(box.Width, box.Height);
        art.Children.Insert(0, new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(box.X - ((side - box.Width) / 2), box.Y - ((side - box.Height) / 2), side, side))));
        return Frozen(new DrawingImage(art));
    }

    /// <summary>
    /// Shows or hides the moving mark: it moves only while it is on screen. Shown, the storyboard begins, where it was stopped if it
    /// ran before; hidden, it is stopped and released. Not paused: WPF keeps working every frame for a paused storyboard.
    /// Does nothing for the still mark.
    /// </summary>
    public void SetShown(bool shown)
    {
        if (Story is null || shown == IsMoving) { return; }
        if (!shown)
        {
            StoppedAt = Story.GetCurrentTime(Root) ?? TimeSpan.Zero;
            Stop();
            return;
        }
        Story.Begin(Root, true);
        if (StoppedAt > TimeSpan.Zero) { Story.SeekAlignedToLastTick(Root, StoppedAt, TimeSeekOrigin.BeginTime); }
        IsMoving = true;
    }

    /// <summary>Stops and releases the storyboard, so nothing keeps animating once the mark is gone.</summary>
    public void Stop()
    {
        if (Story is null || !IsMoving) { return; }
        Story.Stop(Root);
        Story.Remove(Root);
        IsMoving = false;
    }

    /// <summary>The craft's key frames along its path: across by d * sqrt(.5), up (<paramref name="up"/> -1) by as much.</summary>
    private static DoubleAnimationUsingKeyFrames Along(int up, KeySpline glide, KeySpline arrive)
    {
        double k = Math.Sqrt(0.5) * up;
        DoubleAnimationUsingKeyFrames a = new();
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(Seconds(0))));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(Seconds(7))));
        a.KeyFrames.Add(new SplineDoubleKeyFrame(Ahead * k, KeyTime.FromTimeSpan(Seconds(8.8)), glide));
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(Behind * k, KeyTime.FromTimeSpan(Seconds(9))));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(Behind * k, KeyTime.FromTimeSpan(Seconds(9.5))));
        a.KeyFrames.Add(new SplineDoubleKeyFrame(0, KeyTime.FromTimeSpan(Seconds(11)), arrive));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(Seconds(12))));
        return a;
    }

    private static Canvas NewCanvas() => new() { Width = GridSize, Height = GridSize };

    private static Rectangle Tile(double x, double y, double w, double h, double r, Brush? fill)
    {
        Rectangle e = new() { Width = w, Height = h, RadiusX = r, RadiusY = r };
        if (fill is not null) { e.Fill = fill; }
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        return e;
    }

    /// <summary>The ring: an ellipse about (80, 154), its long axis turned 45 degrees, filled (its surface) or as a stroke (the ring itself).</summary>
    private static Path Ring(double rx, double ry, Brush? fill, Brush? stroke, double width)
    {
        Path p = new()
        {
            Data = Frozen(new EllipseGeometry(new Point(80, 154), rx, ry)),
            RenderTransform = Frozen(new RotateTransform(45, 80, 154)),
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = width,
        };
        return p;
    }

    /// <summary>
    /// Path data and fill colour of each ship part, in mark.svg's order and the ship's own frame (nose toward +x):
    /// engine glow, wings, leading-edge strips, fuselage, nozzle, canopy.
    /// </summary>
    internal static readonly (string Data, string Colour)[] ShipParts =
    [
        (PuddleJumperCraft.Engine, "#E76624"),
        (PuddleJumperCraft.Wings, "#F2F4F6"),
        (PuddleJumperCraft.Edges, "#6B737C"),
        (PuddleJumperCraft.Hull, "#F2F4F6"),
        ("M-44 -8 L-38 -8 L-38 8 L-44 8 Z", "#6B737C"),
        (PuddleJumperCraft.Canopy, "#24405E"),
    ];

    /// <summary>The craft at rest: <see cref="ShipParts"/> turned -45 degrees and set at (139.4, 94.6), 84 units out along its path from the ring.</summary>
    private static Canvas Hull()
    {
        Canvas c = NewCanvas();
        c.RenderTransform = Placed();
        foreach ((string data, string colour) in ShipParts) { c.Children.Add(new Path { Data = Geo(data), Fill = Brush(colour) }); }
        return c;
    }

    /// <summary>The ship's frame on the grid: turned -45 degrees and set at (139.4, 94.6).</summary>
    private static TransformGroup Placed()
    {
        TransformGroup place = new();
        place.Children.Add(new RotateTransform(-45));
        place.Children.Add(new TranslateTransform(139.4, 94.6));
        return Frozen(place);
    }

    private static Geometry Geo(string data) => Frozen(Geometry.Parse(data));

    private static SolidColorBrush Brush(string hex, double opacity = 1.0)
    {
        SolidColorBrush b = new(Hex(hex)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    /// <summary>A colour from '#RRGGBB', parsed as one number so the same code builds for the app (.NET 11) and the setup window (.NET Framework 4.8).</summary>
    internal static Color Hex(string hex)
    {
        uint rgb = Convert.ToUInt32(hex.Substring(1, 6), 16);   // base 16 is culture-free; no span form, so the same call builds for both
        return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    private static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }

    private static TimeSpan Seconds(double s) => TimeSpan.FromSeconds(s);

    private static T Aim<T>(T a, DependencyObject target, PropertyPath path) where T : Timeline
    {
        Storyboard.SetTarget(a, target);
        Storyboard.SetTargetProperty(a, path);
        return a;
    }

    /// <summary>One flake of snow, or one still star: its centre, radius and opacities on mark.svg's grid, and its fall and sway.</summary>
    internal readonly record struct Flake(double X, double Y, double Radius, double StillOpacity, double SnowOpacity, double FallSeconds, double Sway, double SwayCycle);
}
