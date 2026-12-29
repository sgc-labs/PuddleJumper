// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The app calls a sharing program an earlier version only when that version came with it, so every sgc-snowflake.exe hash that
/// snowflake\SHA256SUMS ever held, but the one it holds now, must be in <see cref="SnowflakeOperations.EarlierExeSha256"/>. A pin changed
/// without adding the old one would make the next upgrade say "a different version" where "a newer version is ready" is true.
/// Read from git's history of the file; skipped where there is none to read (git missing, or a shallow clone), never a pass that checked nothing.
/// </summary>
public sealed class EarlierPinsTests
{
    private static string? Git(params string[] args)
    {
        try
        {
            System.Diagnostics.ProcessStartInfo start = new("git", ["-C", Repo.Root, .. args]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using System.Diagnostics.Process? git = System.Diagnostics.Process.Start(start);
            if (git is null) { return null; }
            string output = git.StandardOutput.ReadToEnd();
            _ = git.StandardError.ReadToEnd();
            git.WaitForExit();
            return git.ExitCode == 0 ? output : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    /// <summary>Every sgc-snowflake.exe hash the file has held, from its whole history; null when that history cannot be read.</summary>
    private static HashSet<string>? PinsEverMade()
    {
        if (Git("rev-parse", "--is-shallow-repository")?.Trim() != "false") { return null; }
        string? commits = Git("log", "--format=%H", "--", "snowflake/SHA256SUMS");
        if (string.IsNullOrWhiteSpace(commits)) { return null; }
        HashSet<string> pins = new(StringComparer.Ordinal);
        foreach (string commit in commits.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string? sums = Git("show", commit + ":snowflake/SHA256SUMS");
            if (sums is null) { continue; }   // a commit that removed the file
            foreach (string line in sums.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && parts[1].TrimStart('*') == "sgc-snowflake.exe") { _ = pins.Add(parts[0].ToLowerInvariant()); }
            }
        }
        return pins;
    }

    private sealed class HistoryFactAttribute : FactAttribute
    {
        public HistoryFactAttribute()
        {
            if (PinsEverMade() is null) { Skip = "git or the full history of snowflake/SHA256SUMS is not available here, so the earlier pins cannot be listed"; }
        }
    }

    [HistoryFact]
    public void EveryPastPinIsListedAsEarlierButNotTheCurrent()
    {
        HashSet<string> ever = PinsEverMade()!;
        Assert.Contains(SnowflakeOperations.PinnedExeSha256, ever);   // the history was read: it holds the pin in force now
        ever.Remove(SnowflakeOperations.PinnedExeSha256);
        Assert.NotEmpty(ever);
        string[] missing = [.. ever.Where(h => !SnowflakeOperations.EarlierExeSha256.Contains(h, StringComparer.Ordinal)).Order(StringComparer.Ordinal)];
        Assert.True(missing.Length == 0, "add to SnowflakeOperations.EarlierExeSha256: " + string.Join(", ", missing));
        Assert.DoesNotContain(SnowflakeOperations.PinnedExeSha256, SnowflakeOperations.EarlierExeSha256);
    }

    /// <summary>
    /// A settings change writes the <c>PauseOnMetered</c> line only for a program known to read it: the pinned one, or one in
    /// <see cref="SnowflakeOperations.EarlierMeteredExeSha256"/>. Every program since the first that read the line reads it, so the
    /// programs from before it are a closed list and every later pin goes into the metered one.
    /// </summary>
    [Fact]
    public void EveryEarlierPinSinceTheFirstThatReadsTheLimitedDataLineIsInBothLists()
    {
        IReadOnlyList<string> metered = SnowflakeOperations.EarlierMeteredExeSha256;
        int before = SnowflakeOperations.EarlierExeSha256.Count - metered.Count;
        Assert.True(before == 20, "a later pin goes into SnowflakeOperations.EarlierMeteredExeSha256, not the older ones");
        Assert.Equal(metered, SnowflakeOperations.EarlierExeSha256.Skip(before));
        Assert.DoesNotContain(SnowflakeOperations.PinnedExeSha256, metered);
    }

    /// <summary>Every program since 0.9.2's keeps a stop through a restart, so the ones that forget it are a closed list too.</summary>
    [Fact]
    public void EveryEarlierPinSinceTheFirstThatKeepsAStopIsInItsList()
    {
        IReadOnlyList<string> keeps = SnowflakeOperations.EarlierKeepsStopExeSha256;
        int before = SnowflakeOperations.EarlierExeSha256.Count - keeps.Count;
        Assert.True(before == 27, "a later pin goes into SnowflakeOperations.EarlierKeepsStopExeSha256, not the older ones");
        Assert.Equal(keeps, SnowflakeOperations.EarlierExeSha256.Skip(before));
        Assert.StartsWith("8b517c92", SnowflakeOperations.EarlierExeSha256[before - 1], StringComparison.Ordinal);   // 0.9.1's, the last that forgets
    }
}
