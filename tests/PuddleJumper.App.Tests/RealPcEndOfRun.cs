// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Xunit.Abstractions;
using Xunit.Sdk;

// The test that ends the run is the one that says whether any test reached the real PC (PuddleJumper#1): see RealPcEndOfRun.
[assembly: Xunit.TestCollectionOrderer("PuddleJumper.App.Tests.RealPcLastOrderer", "PuddleJumper.App.Tests")]

namespace PuddleJumper.App.Tests;

/// <summary>Puts the collection of <see cref="RealPcEndOfRun"/> after every other, and leaves the rest in the order xunit gives them.</summary>
public sealed class RealPcLastOrderer : ITestCollectionOrderer
{
    internal const string CollectionName = "RealPcLast";

    /// <inheritdoc />
    public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> testCollections)
    {
        List<ITestCollection> all = [.. testCollections];
        return [.. all.Where(c => !c.DisplayName.Contains(CollectionName, StringComparison.Ordinal)), .. all.Where(c => c.DisplayName.Contains(CollectionName, StringComparison.Ordinal))];
    }
}

/// <summary>
/// The end of the run: no test (and so no window a test built) reached the real PC (<see cref="RealPcSeam"/>, PuddleJumper#1). A window asks the PC about its service, its proxy, its
/// program file, its lists of countries and its installer unless the test or TestInit answers instead, and what the PC says changes what a window says, so a test that reaches
/// one passes on one PC and not on another. This is the last test to run (<see cref="RealPcLastOrderer"/>), so it names every seam any test before it reached; a run that leaves
/// it out by a filter does not ask.
/// </summary>
[Collection(RealPcLastOrderer.CollectionName)]
public sealed class RealPcEndOfRun
{
    [Fact]
    public void NoTestInTheRunReachedTheRealPc()
    {
        string? problem = RealPcReport.Problem(RealPc.Counts);
        Assert.True(problem is null, problem);
    }
}

/// <summary>What the end of the run says about the real PC.</summary>
internal static class RealPcReport
{
    /// <summary>Null when no seam was reached; else the sentence that fails the run.</summary>
    internal static string? Problem(RealPcCounts counts)
    {
        IReadOnlyList<(RealPcSeam Seam, int Count)> reaches = counts.Reaches();
        return reaches.Count == 0 ? null
            : "A test reached the real PC, so what it showed depended on the PC it ran on (PuddleJumper#1): "
              + string.Join(", ", reaches.Select(r => $"{r.Seam} x{r.Count}"))
              + ". Give the window the answer it should have (its own property, or the stand-in TestInit sets).";
    }
}
