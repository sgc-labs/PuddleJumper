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
    /// <summary>The real main window in every state, three across.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void TheMainWindowDrawsInEveryState(BrandMode mode) => Sta.Run(() => Scenes.Sheet(mode, "main-states", scale => MainWindowCells(mode, scale)));

    private static IEnumerable<Border> MainWindowCells(BrandMode mode, double scale)
    {
        foreach (MainMockState state in MainMockState.All)
        {
            MainWindow w = RealMainPicturesTests.Shown(state, mode);
            System.Windows.Media.Imaging.RenderTargetBitmap shot = Scenes.LaptopShot(w, scale)!;
            w.Close();
            yield return Scenes.Cell(mode, "Puddle Jumper", shot, hideTitle: true);
        }
    }
}
