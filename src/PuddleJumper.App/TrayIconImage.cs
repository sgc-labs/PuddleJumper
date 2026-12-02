// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Midway.Core;
using Midway.Shell;

namespace PuddleJumper.App;

/// <summary>Puddle Jumper's tray icon: its own embedded icon, drawn with the shared health mark (<see cref="TrayIconPainter"/>).</summary>
internal static class TrayIconImage
{
    private const string IconResource = "PuddleJumper.icon-32.png";   // embedded: no pack: address, so it loads with or without an Application

    /// <summary>The colour of the mark for a level.</summary>
    internal static Color DotColour(SummaryLevel level) => TrayIconPainter.DotColour(level);

    /// <summary>The icon with the mark for a level, as a frozen 32 by 32 picture.</summary>
    internal static BitmapSource Render(SummaryLevel level)
    {
        using Stream png = Open();
        return TrayIconPainter.Render(png, level);
    }

    /// <summary>The same picture as a Windows icon (the tray library takes only that). It owns its handle; make four, once.</summary>
    internal static System.Drawing.Icon RenderIcon(SummaryLevel level)
    {
        using Stream png = Open();
        return TrayIconPainter.RenderIcon(png, level);
    }

    private static Stream Open() => typeof(TrayIconImage).Assembly.GetManifestResourceStream(IconResource)
        ?? throw new InvalidOperationException("The tray icon is missing from the app.");
}