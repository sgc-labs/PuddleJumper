// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;

namespace PuddleJumper.App;

/// <summary>
/// The one place that reads the sharing program really installed on this PC, for the main window and for Settings alike.
/// <see cref="TestReader"/> is null in the app, so the app always reads the PC; the tests' start-up sets it once, so a window a test builds
/// never says anything about the machine the tests happen to run on (an update card that appears late on a slow runner is announced, and a test
/// counting what was said then sees one announcement too many).
/// </summary>
internal static class SharingProgramReader
{
    /// <summary>What a window reads instead of the PC; null in the app.</summary>
    internal static Func<CancellationToken, Task<SharingProgramState>>? TestReader { get; set; }

    /// <summary>How many times the real PC was read; a test asserts it stays 0 (<see cref="RealPcSeam.SharingProgram"/>).</summary>
    internal static int RealReads => RealPc.Counts.Of(RealPcSeam.SharingProgram);

    internal static Task<SharingProgramState> ReadAsync(CancellationToken cancel)
    {
        if (TestReader is { } fake) { return fake(cancel); }
        RealPc.Counts.Reached(RealPcSeam.SharingProgram);
        try { return SharingProgramUpdate.CheckAsync(SnowflakeProxy.RootPath, SnowflakeOperations.PinnedExeSha256, SnowflakeOperations.InstalledExePath(AppContext.BaseDirectory), SnowflakeOperations.EarlierExeSha256, cancel); }
        catch (Exception e) when (e is not OutOfMemoryException) { return Task.FromResult(SharingProgramState.Unknown); }   // nothing is offered on a guess
    }
}
