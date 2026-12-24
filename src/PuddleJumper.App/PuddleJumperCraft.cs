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
using System.Windows.Media;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// The craft of assets\logo-pj\mark.svg by itself, for the picture at the top of the main window and of setup
/// (<see cref="RingPicture.Craft"/>): about 100 long, its nose to the right and its middle at 0,0. On its way it wears the mark's own
/// colours, dark on a light sky; standing beside the ring it is grey, with no glow; in high contrast it is Windows' text colour with its
/// canopy and wing lines cut out.
/// </summary>
/// <remarks>It builds for .NET Framework 4.8 too: setup's window draws the same craft.</remarks>
internal static class PuddleJumperCraft
{
    /// <summary>The parts' shapes, as in mark.svg, in the ship's own frame.</summary>
    internal const string Engine = "M-44 -6 L-49 -5 Q-52 0 -49 5 L-44 6 Z",
        Wings = "M6 -10 L-16 -36 L-28 -36 L-28 -10 Z M6 10 L-16 36 L-28 36 L-28 10 Z",
        Edges = "M6 -10 L-16 -36 L-23 -36 L-1 -10 Z M6 10 L-16 36 L-23 36 L-1 10 Z",
        Hull = "M56 0 Q42 -11 26 -12 L-42 -12 L-44 -10 L-44 10 L-42 12 L26 12 Q42 11 56 0 Z",
        Canopy = "M36 0 Q34 -6.5 23 -6.5 Q12 -6.5 10 0 Q12 6.5 23 6.5 Q34 6.5 36 0 Z";

    /// <summary>
    /// The cut lines behind each wing's leading edge in mark-mono.svg, which stand for the edges where there is one colour.
    /// </summary>
    internal const string Cuts = "M-1 -10 L-23 -36 L-27 -36 L-5 -10 Z M-1 10 L-23 36 L-27 36 L-5 10 Z";

    /// <summary>The colours of one look, as RRGGBB; no edges where it stands parked.</summary>
    internal readonly record struct Paint(uint Body, uint? Edges, uint Canopy, uint Engine);

    /// <summary>
    /// The colours on a light sky or a dark one, on its way or parked (DESIGN_SYSTEM.md section 2.5: the craft's colours are its app's).
    /// </summary>
    internal static Paint For(BrandMode mode, bool flying) => (mode == BrandMode.Dark, flying) switch
    {
        (false, true) => new(0x1E2227, 0x6B737C, 0x338CED, 0xE76624),
        (true, true) => new(0xF2F4F6, 0x6B737C, 0x24405E, 0xE76624),
        (false, false) => new(0x4F5968, null, 0x9AA6B5, 0x9AA6B5),
        (true, false) => new(0xAFB9C6, null, 0x333C48, 0x566273),
    };

    /// <summary>The craft for <see cref="RingPicture.Craft"/>, frozen.</summary>
    internal static Drawing Draw(CraftLook look)
    {
        DrawingGroup craft = new();
        if (look.Mode == BrandMode.HighContrast)
        {
            Add(craft, look.Ink, Wings);
            Add(craft, look.Ink, Hull);
            Add(craft, look.Page, Canopy);
            Add(craft, look.Page, Cuts);
        }
        else
        {
            Paint paint = For(look.Mode, look.Flying);
            Add(craft, Brush(paint.Engine), Engine);
            Add(craft, Brush(paint.Body), Wings);
            if (paint.Edges is { } edges) { Add(craft, Brush(edges), Edges); }
            Add(craft, Brush(paint.Body), Hull);
            Add(craft, Brush(paint.Canopy), Canopy);
        }
        craft.Freeze();
        return craft;
    }

    // the colour as it is now: in high contrast the ink and the page are Windows' own live colours, which cannot be frozen
    private static void Add(DrawingGroup to, Brush fill, string shape) => to.Children.Add(new GeometryDrawing(fill.CloneCurrentValue(), null, Geometry.Parse(shape)));

    private static SolidColorBrush Brush(uint rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
}
