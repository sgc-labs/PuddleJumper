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

    /// <summary>
    /// Since #130 the app's and the helper's own code is in .dll files beside them. The release page's signing step names every .dll file the packaging page's
    /// "Signing" says is to be signed, so the two never disagree; and its checksum step says the list does not have them, rather than letting it seem whole.
    /// </summary>
    [Fact]
    public void TheReleasePageNamesEveryLibraryThePackagingPageSaysToSign()
    {
        string packaging = File.ReadAllText(Repo.File("docs/packaging-puddle-jumper.md"));
        string signing = packaging[packaging.IndexOf("## Signing", StringComparison.Ordinal)..packaging.IndexOf("## What the owner still must do", StringComparison.Ordinal)];
        string[] libraries = [.. System.Text.RegularExpressions.Regex.Matches(signing, "`([A-Za-z.]+\\.dll)`").Select(m => m.Groups[1].Value).Distinct()];
        Assert.Equal(9, libraries.Length);   // our five, the tray icon library's three, the setup window's Sgc.Setup.dll; Sgc.Shell.dll is named for both
        string page = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        string step = page[page.IndexOf("### Step 14.", StringComparison.Ordinal)..page.IndexOf("2. **Where it is listed**", StringComparison.Ordinal)];
        foreach (string library in libraries)
        {
            Assert.True(step.Contains("`" + library + "`", StringComparison.Ordinal), library + " is to be signed (docs/packaging-puddle-jumper.md) but the release page's signing step does not name it");
        }
        Assert.Contains("the list does not have those yet", page, StringComparison.Ordinal);
    }
}
