// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

public sealed partial class DesignGalleryTests
{
    /// <summary>The real Settings with every note closed, and with them open.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void SettingsDrawsWithItsNotesClosedAndOpen(BrandMode mode) => Sta.Run(() => Scenes.Sheet(mode, "settings", scale => SettingsCells(mode, scale), width: 1060));

    private static IEnumerable<Border> SettingsCells(BrandMode mode, double scale)
    {
        foreach (bool open in new[] { false, true })
        {
            SettingsWindow w = RealSettingsPicturesTests.Shown(mode, open, problem: false);
            System.Windows.Media.Imaging.BitmapSource shot = Scenes.LaptopPicture(w, scale, Scenes.Backdrop(mode), bottom: false)!;
            w.Close();
            yield return Scenes.Cell(shot);
        }
    }

    /// <summary>The same two windows scrolled to their end: what a laptop screen hides below the fold.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void SettingsDrawsScrolledToItsEnd(BrandMode mode) => Sta.Run(() => Scenes.Sheet(mode, "settings-bottom", scale => SettingsBottomCells(mode, scale), width: 1060));

    private static IEnumerable<Border> SettingsBottomCells(BrandMode mode, double scale)
    {
        foreach (bool open in new[] { false, true })
        {
            SettingsWindow w = RealSettingsPicturesTests.Shown(mode, open, problem: false);
            System.Windows.Media.Imaging.BitmapSource? shot = Scenes.LaptopPicture(w, scale, Scenes.Backdrop(mode), bottom: true);
            w.Close();
            if (shot is not null) { yield return Scenes.Cell(shot); }
        }
    }
}
