// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// docs/audit/release-gate.json names the code that runs as administrator, sets up, updates and removes. A change in it is audited again by
/// the full audit's model, so a file missing from the list would get a weaker look without a word.
/// </summary>
public sealed partial class SensitivePathsTests
{
    private const string App = "src/PuddleJumper.App/", Library = "lib/sgc-shared/";

    /// <summary>What code in the app names when it starts the helper or a setup, or gives up administrator rights.</summary>
    [GeneratedRegex(@"\b(ElevatedLauncher|UnelevatedShell|WindowsElevation|SetupStart|AppUpdate)\b|""runas""")]
    private static partial Regex CrossesTheBoundary();

    /// <summary>What a window of the library names when it shows what the helper answered.</summary>
    [GeneratedRegex("\\bElevated(Outcome|Result)\\b")]
    private static partial Regex ShowsTheAnswer();

    [GeneratedRegex(@"<ProjectReference Include=""([^""]+)""")]
    private static partial Regex Reference();

    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex Comment();

    private static string[] Listed()
    {
        using JsonDocument gate = JsonDocument.Parse(File.ReadAllText(Repo.File("docs/audit/release-gate.json")));
        return [.. gate.RootElement.GetProperty("sensitivePaths").EnumerateArray().Select(p => p.GetString()!)];
    }

    /// <summary>As the gate matches: a name that ends in / is a folder, any other the whole path.</summary>
    private static bool IsListed(string path, string[] listed) =>
        listed.Any(p => p.EndsWith('/')
            ? path.StartsWith(p, StringComparison.OrdinalIgnoreCase)
            : path.Equals(p, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void EveryListedPathIsThere()
    {
        string[] listed = Listed();
        Assert.Equal(listed.Distinct(StringComparer.OrdinalIgnoreCase), listed);
        Assert.All(listed, p => Assert.True(p.EndsWith('/') ? Directory.Exists(Repo.File(p)) : File.Exists(Repo.File(p)), p + " is gone"));
    }

    /// <summary>The helper runs as administrator, and so does every project built into it.</summary>
    [Fact]
    public void EveryProjectInTheHelperIsListed()
    {
        string[] listed = Listed();
        HashSet<string> found = [];
        Queue<string> left = new(["src/PuddleJumper.Elevated/PuddleJumper.Elevated.csproj"]);
        while (left.TryDequeue(out string? project))
        {
            if (!found.Add(project)) { continue; }
            string folder = Path.GetDirectoryName(Repo.File(project))!;
            foreach (Match m in Reference().Matches(File.ReadAllText(Repo.File(project))))
            {
                string to = m.Groups[1].Value.Replace("$(SgcRoot)", Library, StringComparison.Ordinal).Replace('\\', '/');
                left.Enqueue(to.StartsWith("lib/", StringComparison.Ordinal) ? to
                    : Path.GetRelativePath(Repo.File("."), Path.GetFullPath(Path.Join(folder, to))).Replace('\\', '/'));
            }
        }
        Assert.Equal([Library + "src/Sgc.Core/Sgc.Core.csproj", "src/PuddleJumper.Core/PuddleJumper.Core.csproj",
            "src/PuddleJumper.Elevated/PuddleJumper.Elevated.csproj"], found.Order(StringComparer.Ordinal));
        Assert.All(found, p => Assert.Contains(p[..(p.LastIndexOf('/') + 1)], listed));
    }

    [Theory]
    [InlineData("src/PuddleJumper.Setup/")]
    [InlineData("installer/")]
    [InlineData("tools/PjPack/")]
    [InlineData(Library + "src/Sgc.Setup/")]
    [InlineData(Library + "src/Sgc.Launcher/")]
    public void SetupAndTheInstallerAreListedWhole(string folder) => Assert.Contains(folder, Listed());

    [Fact]
    public void EveryFileOfTheAppThatCrossesTheBoundaryIsListed() => AllListed(App, CrossesTheBoundary(), "RefusalFixes.cs");

    [Fact]
    public void EveryWindowOfTheLibraryThatShowsTheHelpersAnswerIsListed() =>
        AllListed(Library + "src/Sgc.Shell/", ShowsTheAnswer(), "ProgressWindow.xaml.cs");

    private static void AllListed(string folder, Regex named, string known)
    {
        string[] listed = Listed();
        string[] crossing = [.. Directory.EnumerateFiles(Repo.File(folder), "*.cs")
            .Where(f => named.IsMatch(Comment().Replace(File.ReadAllText(f), string.Empty)))
            .Select(f => folder + Path.GetFileName(f))];
        Assert.Contains(folder + known, crossing);
        Assert.All(crossing, f => Assert.True(IsListed(f, listed), f + " is not in docs/audit/release-gate.json"));
    }
}
