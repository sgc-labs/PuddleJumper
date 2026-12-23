// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class TextScaleTests
{
    [Fact]
    public void SettingsWidensSoNumberBoxesFit() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            PjSettings w = new(Now, 0);
            Looks.ShowOutOfSight(w);
            Assert.True(w.Width > 460);
            Assert.Equal(171, w.APeople.Width);   // 76 wide at 100% (wide enough for 999999 GB)
            w.Close();
        }
    });
}
