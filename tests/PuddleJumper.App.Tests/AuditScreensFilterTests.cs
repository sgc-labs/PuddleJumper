// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// tools/Update-AuditScreens.ps1 picks the tests that draw the audit's pictures by name. A test renamed or removed matches nothing, and dotnet test
/// passes all the same, so its pictures would quietly stop being drawn. This reads the script's filter and fails for any name it gives that no test has.
/// </summary>
public sealed partial class AuditScreensFilterTests
{
    [GeneratedRegex(@"FullyQualifiedName~(?<class>[A-Za-z0-9]+Tests)\.(?<method>[A-Za-z0-9]+)")]
    private static partial Regex NamedTest();

    private static string Script()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string file = Path.Combine(dir.FullName, "tools", "Update-AuditScreens.ps1");
            if (File.Exists(file)) { return File.ReadAllText(file); }
        }
        throw new InvalidOperationException("tools/Update-AuditScreens.ps1 was not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void EveryTestThePictureScriptNamesExists()
    {
        string script = Script();
        Assert.Contains("FullyQualifiedName~PuddleJumper.App.Tests.Design.", script, StringComparison.Ordinal);
        MatchCollection named = NamedTest().Matches(script);
        Assert.True(named.Count >= 2, "the script names the main window's and Settings' smallest-size pictures");
        Assembly tests = typeof(AuditScreensFilterTests).Assembly;
        foreach (Match m in named)
        {
            Type? type = tests.GetType("PuddleJumper.App.Tests." + m.Groups["class"].Value);
            Assert.True(type is not null, $"no test class {m.Groups["class"].Value}");
            Assert.True(type!.GetMethod(m.Groups["method"].Value) is not null, $"no test {m.Value["FullyQualifiedName~".Length..]}");
        }
    }

    [Fact]
    public void TheDesignTestsTheScriptRunsExist() =>
        Assert.Contains(typeof(AuditScreensFilterTests).Assembly.GetTypes(), t => t.Namespace == "PuddleJumper.App.Tests.Design" && t.Name.EndsWith("Tests", StringComparison.Ordinal));
}
