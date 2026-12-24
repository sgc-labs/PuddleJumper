// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// CHANGELOG.md (repository root) says what changed in each version, in Keep a Changelog's shape (docs\release-puddle-jumper.md, "Freeze the words").
/// A release with no entry for its own version fails here, so the release cannot go out without its notes.
/// </summary>
public sealed class ChangelogTests
{
    private static readonly string[] Parts = ["Highlights", "Added", "Changed", "Fixed", "Security"];

    /// <summary>One version's entry: its heading text, what follows the dash, and its parts with their lines.</summary>
    private sealed record Entry(string Version, string When, Dictionary<string, List<string>> Parts);

    private static List<Entry> Read()
    {
        string[] lines = File.ReadAllLines(Repo.File("CHANGELOG.md"));
        List<Entry> entries = [];
        List<string>? part = null;
        foreach (string line in lines)
        {
            Match heading = Regex.Match(line, @"^## \[(?<v>[^\]]+)\] - (?<w>.+)$");
            if (heading.Success)
            {
                entries.Add(new Entry(heading.Groups["v"].Value, heading.Groups["w"].Value, []));
                part = null;
                continue;
            }
            if (entries.Count == 0) { continue; }
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                part = [];
                entries[^1].Parts[line[4..].Trim()] = part;
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                // a line outside a part has no heading to say what it is
                Assert.IsType<List<string>>(part).Add(line[2..].Trim());
            }
            else
            {
                Assert.True(part is null || string.IsNullOrWhiteSpace(line), $"in {entries[^1].Version}, a line under a part that does not start with a dash (About would leave it out): {line}");
            }
        }
        return entries;
    }

    [Fact]
    public void TheRunningVersionHasItsEntry()
    {
        string current = CurrentVersion.Number;
        Assert.Contains(Read(), e => e.Version == current || e.Version.StartsWith(current + " ", StringComparison.Ordinal));
    }

    [Fact]
    public void EntriesAreNewestFirstAndOnlyTheNewestIsUnreleased()
    {
        List<Entry> entries = Read();
        Assert.NotEmpty(entries);
        List<Version> versions = [.. entries.Select(e => System.Version.Parse(e.Version.Split(' ')[0]))];
        Assert.Equal([.. versions.OrderByDescending(v => v)], versions);
        Assert.Equal(versions.Count, versions.Distinct().Count());
        foreach (Entry entry in entries.Skip(1))
        {
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", entry.When);   // a published version says when
        }
        Assert.Matches(@"^(\d{4}-\d{2}-\d{2}|not released yet)$", entries[0].When);
    }

    [Fact]
    public void EveryEntryHasLinesInKnownPartsAndAHighlightsPartIsNeverEmpty()
    {
        foreach (Entry entry in Read())
        {
            Assert.NotEmpty(entry.Parts);
            foreach ((string name, List<string> lines) in entry.Parts)
            {
                Assert.Contains(name, Parts);
                Assert.NotEmpty(lines);   // a part with a heading and nothing under it is a mistake
                Assert.All(lines, l => Assert.False(string.IsNullOrWhiteSpace(l)));
            }
            Assert.Contains(entry.Parts.Keys, k => k != "Highlights");   // Highlights picks out some of a release's changes; it never replaces the list
        }
    }
}
