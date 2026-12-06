// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's tray icon: its own hand-drawn pixel maps (assets\logo-pj\tray-spec.md) for a dark taskbar, a light taskbar
/// and high contrast, at 16, 20 and 24 pixels and doubled for 32, drawn with the shared health badge (<see cref="TrayIconPainter"/>).
/// </summary>
internal static class TrayIconImage
{
    private static readonly Lazy<TrayMarkSet> Set = new(Load);

    /// <summary>The pixel maps and their colours, read once from the program itself.</summary>
    internal static TrayMarkSet Marks => Set.Value;

    /// <summary>The colour of the badge's mark for a level.</summary>
    internal static Color DotColour(SummaryLevel level) => TrayIconPainter.DotColour(level);

    /// <summary>The icon with the badge for a level, as a frozen picture of the look's size.</summary>
    internal static BitmapSource Render(SummaryLevel level, TrayLook look) => TrayIconPainter.Render(Marks, level, look);

    /// <summary>The same picture as a Windows icon (the tray library takes only that). It owns its handle; make a few, once.</summary>
    internal static System.Drawing.Icon RenderIcon(SummaryLevel level, TrayLook look) => TrayIconPainter.RenderIcon(Marks, level, look);

    private static TrayMarkSet Load()
    {
        Color blue = Color.FromRgb(0x33, 0x8C, 0xED);
        Dictionary<char, Color> dark = new()
        {
            ['B'] = blue,                                       // the ring, blue on its left side
            ['P'] = Color.FromRgb(0x8D, 0x79, 0x88),            // mauve where it turns
            ['O'] = Color.FromRgb(0xE7, 0x66, 0x24),            // orange on its right
            ['U'] = Color.FromArgb(0x47, 0x33, 0x8C, 0xED),     // its surface: the blue at 28%
            ['W'] = Color.FromRgb(0xF2, 0xF4, 0xF6),            // the craft's body and wings
            ['L'] = Color.FromRgb(0x6B, 0x73, 0x7C),            // slate: the leading edge of each wing
            ['C'] = Color.FromRgb(0x24, 0x40, 0x5E),            // its canopy, dark glass (the light taskbar's maps draw the canopy in the ring's blue instead)
            ['E'] = Color.FromRgb(0xE7, 0x66, 0x24),            // its engine glow, the ring's orange
        };
        Dictionary<char, Color> light = new(dark);
        _ = light.Remove('W');
        _ = light.Remove('C');                                  // the canopy is 1.25:1 on the light craft: a C in a light map must fail, not show an invisible canopy
        light['D'] = Color.FromRgb(0x2B, 0x30, 0x37);           // the craft on a light taskbar
        Dictionary<char, Color> mono = new() { ['#'] = Colors.Black };   // the painter uses the system's text colour
        return new TrayMarkSet(
            new TrayMarkLook(Maps(size => $"map-{size}"), dark),
            new TrayMarkLook(Maps(size => $"map-{size}-light"), light),
            new TrayMarkLook(Maps(size => $"map-mono-{size}"), mono));
    }

    private static List<TrayPixelMap> Maps(Func<int, string> file)
    {
        List<TrayPixelMap> maps = [];
        foreach (int size in new[] { 16, 20, 24 })
        {
            string name = $"PuddleJumper.maps.{file(size)}.txt";
            using Stream stream = typeof(TrayIconImage).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException("The tray icon is missing from the app.");
            using StreamReader reader = new(stream);
            maps.Add(TrayPixelMap.Parse(reader.ReadToEnd()));
        }
        return maps;
    }
}
