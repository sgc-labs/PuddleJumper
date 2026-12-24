// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's elevated helper is built the way every app's is (lib/sgc-shared/docs/elevated-helper.md): the shared props, a Program.cs that is the call and an allowlist, nothing else.</summary>
public sealed class ElevatedHelperProjectTests
{
    [Fact]
    public void TheHelpersOfThisRepositoryAreBuiltTheSharedWay() => ElevatedHelperProject.AssertEveryHelperFollowsTheSharedShape();
}
