// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's's real elevated helper, as built, and the support log (issue sgc-labs/Chappaai#180): a helper that refuses to run leaves no log and no folder for one.</summary>
public sealed class ElevatedHelperLogTests
{
    [Fact]
    public void AHelperThatRefusesToRunLeavesNoSupportFolderBesideItself() => ElevatedHelperChecks.AssertARefusingHelperLeavesNoSupportFolderBesideItself("PuddleJumper.Elevated");
}
