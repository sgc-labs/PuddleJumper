// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App.Tests;

/// <summary>
/// <c>SHA256SUMS.txt</c> lists every program in the installer, each taken out of the installer's own cabinet (#74): the script that makes it, and the release page's
/// command for it. The script is run on a real installer by hand (it needs msiexec and the real MSI); these tests keep it and the page in step (the six names are checked against the script and the page, not against the installer itself).
/// </summary>
public sealed class PjReleaseSumsTests
{
    private static readonly string[] Programs = ["PuddleJumper.App.exe", "PuddleJumper.Elevated.exe", "PuddleJumper.Elevated.Helper.exe", "sgc-snowflake.exe", "Puddle Jumper.exe", "Update.exe"];

    [Fact]
    public void TheScriptListsExactlyTheSixPrograms()
    {
        string script = File.ReadAllText(Repo.File("tools/Get-ReleaseSums.ps1"));
        string line = script.Split('\n').Single(l => l.StartsWith("$Programs = ", StringComparison.Ordinal));
        string[] named = [.. System.Text.RegularExpressions.Regex.Matches(line, "'([^']+)'").Select(m => m.Groups[1].Value)];
        Assert.Equal(Programs, named);
        // taken out of the installer itself, installing nothing, and refusing when a program is missing or doubled
        Assert.Contains("msiexec", script, StringComparison.Ordinal);
        Assert.Contains("'/a'", script, StringComparison.Ordinal);
        Assert.Contains("must hold exactly one", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleasePageGivesTheCommandAndNamesEveryProgram()
    {
        string page = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        Assert.Contains(@".\tools\Get-ReleaseSums.ps1 -Msi dist\PuddleJumper\releases\PuddleJumper-0.9.0-win.msi", page, StringComparison.Ordinal);
        foreach (string program in Programs)
        {
            Assert.Contains("`" + program + "`", page, StringComparison.Ordinal);
        }
    }
}
