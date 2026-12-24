// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A test that skips itself when something is missing must be one that runs somewhere: on the build runner, on a PC with the service, or by hand.
/// A skip that waits for a file from another repository never runs in a checkout of this one, so it can never fail. Every file that sets a skip is
/// listed here, so a new one is looked at before it is added.
/// </summary>
public sealed class ConditionalSkipTests
{
    private static readonly Regex SetsSkip = new(@"\bSkip\s*=(?!=)", RegexOptions.CultureInvariant);

    /// <summary>Each file that sets a skip, and when it does: none of them waits for a file that this repository does not have.</summary>
    private static readonly string[] Reviewed =
    [
        "tests/PuddleJumper.App.Tests/EarlierPinsTests.cs",            // git or the history of SHA256SUMS missing: present in every full checkout
        "tests/PuddleJumper.App.Tests/OldNameGoneTests.cs",             // git missing
        "tests/PuddleJumper.App.Tests/PjWindowPlaceTests.cs",           // no real screen of the needed shape
        "tests/PuddleJumper.App.Tests/RealDesktopTests.cs",             // run by hand on a real desktop
        "tests/PuddleJumper.App.Tests/TrayIconRefusedTests.cs",         // a desktop in view, with a taskbar: the tests' own desktop has none
        "tests/PuddleJumper.Core.Tests/ServiceInstalled.cs",            // a Windows service not on this PC
        "tests/PuddleJumper.Core.Tests/SnowflakeLifecycleWindowsTests.cs",   // needs an administrator and no real proxy
    ];

    [Fact]
    public void OnlyReviewedFilesSkipATest()
    {
        string tests = Path.Combine(Repo.Root, "tests");
        List<string> setting = [];
        foreach (string file in Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(Repo.Root, file).Replace('\\', '/');
            if (name.Contains("/bin/", StringComparison.Ordinal) || name.Contains("/obj/", StringComparison.Ordinal) || name.EndsWith("/ConditionalSkipTests.cs", StringComparison.Ordinal)) { continue; }
            if (File.ReadLines(file).Any(l => SetsSkip.IsMatch(l) && !l.TrimStart().StartsWith("//", StringComparison.Ordinal))) { setting.Add(name); }
        }
        Assert.Contains("tests/PuddleJumper.Core.Tests/ServiceInstalled.cs", setting);   // the scan finds skips at all
        Assert.Equal(Reviewed.Order(StringComparer.Ordinal), setting.Order(StringComparer.Ordinal));
    }
}
