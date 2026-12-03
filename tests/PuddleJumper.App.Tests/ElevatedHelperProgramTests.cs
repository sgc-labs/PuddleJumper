// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper's's real elevated helper, as built (docs/elevated-helper.md): a program with no console and no window, and started by anything but its app,
/// in a folder others can change, or without administrator rights, it does nothing and says nothing. The checks are the shared ones
/// (<see cref="ElevatedHelperChecks"/>), run on this app's own helper.
/// </summary>
public sealed class ElevatedHelperProgramTests
{
    private const string Helper = "PuddleJumper.Elevated";

    [Fact]
    public void TheHelperIsAGraphicalProgramSoWindowsShowsNoConsoleForIt() => ElevatedHelperChecks.AssertIsAGraphicalProgram(Helper);

    [Fact]
    public void TheHelpersManifestAsksForNoMoreThanTheUserHas() => ElevatedHelperChecks.AssertManifestAsksForNoMoreThanTheUserHas(Helper);

    [Fact]
    public Task AHelperStartedByAnythingButItsAppDoesNothingAndSaysNothing() => ElevatedHelperChecks.AssertDoesNothingAndSaysNothingWhenStartedByAnythingButItsApp(Helper);
}
