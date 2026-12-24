// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

/// <summary>The family's rules for a window (DESIGN_SYSTEM.md section 5), held for this app's own windows.</summary>
public sealed class WindowRulesTests
{
    /// <summary>The main window, Settings and About: each grows with the person's text size. Any window added later is looked at too.</summary>
    [Fact]
    public void EveryWindowGrowsWithTheText()
    {
        Assert.Empty(WindowRules.WindowsThatDoNotGrow(Path.Combine(Repo.Root, "src", "PuddleJumper.App"), out int looked));
        Assert.True(looked >= 3, $"only {looked} windows were looked at");
    }

    /// <summary>A link button of the app's own stands in About only.</summary>
    [Fact]
    public void OnlyAboutHasLinkButtonsOfItsOwn() =>
        Assert.Empty(WindowRules.LinksElsewhere(Path.Combine(Repo.Root, "src", "PuddleJumper.App"), "AboutWindow.xaml"));
}
