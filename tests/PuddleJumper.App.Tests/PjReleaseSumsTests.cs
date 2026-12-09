// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App.Tests;

/// <summary>
/// <c>SHA256SUMS.txt</c> lists every program in the setup program, each taken out of the setup program itself (#74): the script that makes it, and the release page's
/// command for it. The script is run on a real setup program by hand (it needs WiX's tool, msiexec and the real build); these tests keep it and the page in step (the five names are checked against the script and the page, not against the setup program itself).
/// </summary>
public sealed class PjReleaseSumsTests
{
    private static readonly string[] Programs = ["PuddleJumper.App.exe", "PuddleJumper.Elevated.exe", "PuddleJumper.Elevated.Helper.exe", "sgc-snowflake.exe", "PuddleJumper.Setup.exe"];

    [Fact]
    public void TheScriptListsExactlyTheFivePrograms()
    {
        string script = File.ReadAllText(Repo.File("tools/Get-ReleaseSums.ps1"));
        string line = script.Split('\n').Single(l => l.StartsWith("$Programs = ", StringComparison.Ordinal));
        string[] named = [.. System.Text.RegularExpressions.Regex.Matches(line, "'([^']+)'").Select(m => m.Groups[1].Value)];
        Assert.Equal(Programs, named);
        // taken out of the setup program itself (WiX's own tool, then the MSI's administrative extraction), installing nothing, and refusing when a program is missing or doubled
        Assert.Contains("burn extract", script, StringComparison.Ordinal);
        Assert.Contains("msiexec", script, StringComparison.Ordinal);
        Assert.Contains("'/a'", script, StringComparison.Ordinal);
        Assert.Contains("must hold exactly one", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleasePageGivesTheCommandAndNamesEveryProgram()
    {
        string page = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        Assert.Contains(@".\tools\Get-ReleaseSums.ps1 -Setup dist\PuddleJumper\releases\PuddleJumperSetup-0.9.0.exe", page, StringComparison.Ordinal);
        foreach (string program in Programs)
        {
            Assert.Contains("`" + program + "`", page, StringComparison.Ordinal);
        }
    }
}
