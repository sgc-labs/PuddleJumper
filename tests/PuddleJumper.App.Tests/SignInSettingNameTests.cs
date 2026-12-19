// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The setting that starts Puddle Jumper when the person signs in has one name, "Open Puddle Jumper when I sign in to Windows": the app, its documents and its gallery
/// never call it anything else. The notes of versions already published, and the tests that list an old name, are the only places one stays.
/// </summary>
public sealed class SignInSettingNameTests
{
    /// <summary>The other names it had, as names are written (capitalised), so prose such as "it can start at sign-in" is not one.</summary>
    private static readonly string[] OldNames = ["Start when I sign in to Windows", "Start with Windows", "Start at sign-in", "Run at startup", "Start when I sign in"];

    /// <summary>The name before "to Windows" was added: the start of today's name, so it counts only where "to Windows" does not follow.</summary>
    private const string ShortName = "Open Puddle Jumper when I sign in";

    private static readonly string[] Kept =
    [
        "docs/release-notes-puddle-jumper-0.8.0-beta.md",
        "docs/release-notes-puddle-jumper-0.9.0.md",
        "tests/PuddleJumper.App.Tests/PjProseNamesTests.cs",
        "tests/PuddleJumper.App.Tests/PjQuotedSentencesTests.cs",
        "tests/PuddleJumper.App.Tests/SignInSettingNameTests.cs",
    ];

    [Fact]
    public void TheSettingHasOneNameEverywhere()
    {
        string root = Repo.File(".");
        string[] where = ["src", "docs", "tests", "tools", "README.md"];
        List<string> found = [];
        foreach (string top in where)
        {
            string full = Path.Combine(root, top);
            IEnumerable<string> files = File.Exists(full) ? [full]
                : Directory.Exists(full) ? Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories) : [];
            foreach (string file in files)
            {
                string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (Kept.Contains(rel) || !IsText(rel) || rel.Contains("/bin/", StringComparison.Ordinal) || rel.Contains("/obj/", StringComparison.Ordinal)
                    || rel.StartsWith("docs/audit/", StringComparison.Ordinal))
                {
                    continue;   // audit reports and pictures quote what was there when they were made
                }
                string text = File.ReadAllText(file);
                found.AddRange(OldNames.Where(n => text.Contains(n, StringComparison.Ordinal)).Select(n => $"{rel}: \"{n}\""));
                if (Count(text, ShortName) > Count(text, ShortName + " to Windows"))
                {
                    found.Add($"{rel}: \"{ShortName}\"");
                }
            }
        }
        Assert.True(found.Count == 0, "Call it \"Open Puddle Jumper when I sign in to Windows\":\n" + string.Join("\n", found));
    }

    [Fact]
    public void TheSettingsWindowShowsThatName()
    {
        Assert.Contains("\"Open Puddle Jumper when I sign in to Windows\"", File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheShortNameIsFoundOnlyWithoutToWindows()
    {
        Assert.Equal(1, Count("Tick Open Puddle Jumper when I sign in.", ShortName) - Count("Tick Open Puddle Jumper when I sign in.", ShortName + " to Windows"));
        Assert.Equal(0, Count("Tick Open Puddle Jumper when I sign in to Windows.", ShortName) - Count("Tick Open Puddle Jumper when I sign in to Windows.", ShortName + " to Windows"));
    }

    private static int Count(string text, string name)
    {
        int n = 0;
        for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + name.Length, StringComparison.Ordinal))
        {
            n++;
        }
        return n;
    }

    private static bool IsText(string path) => Path.GetExtension(path) is ".cs" or ".xaml" or ".md" or ".txt" or ".ps1" or ".wxs" or ".json";
}
