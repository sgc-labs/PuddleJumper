// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The setting that starts Puddle Jumper when the person signs in has one name, "Open Puddle Jumper when I sign in" (#120): the app, its documents and its gallery
/// never call it anything else. The notes of versions already published, and the tests that list an old name, are the only places one stays.
/// </summary>
public sealed class SignInSettingNameTests
{
    /// <summary>The other names it had, as names are written (capitalised), so prose such as "it can start at sign-in" is not one.</summary>
    private static readonly string[] OldNames = ["Start when I sign in to Windows", "Start with Windows", "Start at sign-in", "Run at startup", "Start when I sign in"];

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
                    || rel.StartsWith("docs/audit/", StringComparison.Ordinal) || rel.StartsWith("docs/design/chappaai-malp/", StringComparison.Ordinal))
                {
                    continue;   // the Chappa'ai and MALP concepts are those apps' own words
                }
                string text = File.ReadAllText(file);
                found.AddRange(OldNames.Where(n => text.Contains(n, StringComparison.Ordinal)).Select(n => $"{rel}: \"{n}\""));
            }
        }
        Assert.True(found.Count == 0, "Call it \"Open Puddle Jumper when I sign in\":\n" + string.Join("\n", found));
    }

    [Fact]
    public void TheSettingsWindowShowsThatName()
    {
        Assert.Contains("\"Open Puddle Jumper when I sign in\"", File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml")), StringComparison.Ordinal);
    }

    private static bool IsText(string path) => Path.GetExtension(path) is ".cs" or ".xaml" or ".md" or ".txt" or ".ps1" or ".wxs" or ".json";
}
