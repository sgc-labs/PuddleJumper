// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;

namespace PuddleJumper.App;

/// <summary>
/// Reads the sharing program installed on this PC. Tests set <see cref="TestReader"/> at start-up so a window never reports on the test
/// machine itself.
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
        try
        {
            return SharingProgramUpdate.CheckAsync(SnowflakeProxy.RootPath, SnowflakeOperations.PinnedExeSha256,
                SnowflakeOperations.InstalledExePath(AppContext.BaseDirectory), SnowflakeOperations.EarlierExeSha256,
                SnowflakeOperations.EarlierKeepsStopExeSha256, cancel);
        }
        // nothing is offered on a guess
        catch (Exception e) when (e is not OutOfMemoryException) { return Task.FromResult(SharingProgramState.Unknown); }
    }

    /// <summary>
    /// Whether others can change sharing's folder, looked at on a background thread. No while tests read a fake program instead of the
    /// PC.
    /// </summary>
    /// <param name="helperFollows">As for <see cref="SharingProgramUpdate.IsOpenToOthers(string, bool)"/>.</param>
    internal static Task<bool> IsFolderOpenAsync(bool helperFollows)
    {
        if (TestReader is not null) { return Task.FromResult(false); }
        RealPc.Counts.Reached(RealPcSeam.SharingProgram);
        return Task.Run(() => SharingProgramUpdate.IsOpenToOthers(SnowflakeProxy.RootPath, helperFollows));
    }

    /// <summary>
    /// Whether sharing's folder and program are on disk, without reading the program. Unknown while tests read a fake program instead of
    /// the PC.
    /// </summary>
    internal static SharingProgramPresence Presence()
    {
        if (TestReader is not null) { return SharingProgramPresence.Unknown; }
        RealPc.Counts.Reached(RealPcSeam.SharingProgram);
        return SharingProgramUpdate.Presence(SnowflakeProxy.RootPath);
    }
}
