// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's real elevated helper, as built, and the support log: a helper that refuses to run leaves no log and no folder for one.</summary>
public sealed class ElevatedHelperLogTests
{
    [Fact]
    public void ARefusingHelperLeavesNoSupportFolder() => ElevatedHelperChecks.AssertARefusingHelperLeavesNoSupportFolderBesideItself("PuddleJumper.Elevated");
}
