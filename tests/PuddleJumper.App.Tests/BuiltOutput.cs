// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A program another project built, found in that project's output for the configuration these tests were built in (Debug or Release), never in a
/// publish folder: tests\check.ps1 builds both configurations one after the other, so the newest file across all of bin could be the other one's.
/// </summary>
internal static class BuiltOutput
{
    /// <summary>The configuration these tests were built in, which the projects they reference were built in too.</summary>
    internal const string Configuration =
#if DEBUG
        "Debug";
#else
        "Release";
#endif

    /// <summary>
    /// The newest <paramref name="name"/> under <paramref name="bin"/>\<see cref="Configuration"/> whose path has the folder <paramref name="framework"/> in it
    /// (such as net48), outside any publish folder. Fails the test with what to do, not with an exception, when the build is not there.
    /// </summary>
    internal static string Find(string bin, string name, string framework)
    {
        string folder = Path.Combine(bin, Configuration);
        string build = $"no {Configuration} build of {name} under {bin}: build the solution first (tests\\check.ps1 does)";
        Assert.True(Directory.Exists(folder), build);
        string sep = Path.DirectorySeparatorChar.ToString();
        string[] found = [.. Directory.EnumerateFiles(folder, name, SearchOption.AllDirectories)
            .Where(f => f.Contains(sep + framework + sep, StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains(sep + "publish" + sep, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(File.GetLastWriteTimeUtc)];
        Assert.True(found.Length > 0, build);
        return found[0];
    }
}
