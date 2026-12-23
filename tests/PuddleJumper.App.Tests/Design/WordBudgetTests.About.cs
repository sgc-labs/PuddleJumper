// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Shell.Design;
using Sgc.Shell;

namespace PuddleJumper.App.Tests.Design;

public sealed partial class WordBudgetTests
{
    [Fact]
    public void AboutShowsOneSentenceAndItsButtons() => Sta.Run(() =>
    {
        Assert.InRange(Shown(BrandMode.Light, new AboutMock()), 45, 46);   // 55 until #301; the drawing has no What's new (the window has it, and 48 words: RealAboutProgressTests)
        Assert.True(Behind(BrandMode.Light, new AboutMock(), new AboutMock()) >= 50, "the small print is behind its disclosure");
    });
}
