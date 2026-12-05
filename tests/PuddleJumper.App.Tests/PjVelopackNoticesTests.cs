// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The Rust crates inside Velopack's own programs (<c>Update.exe</c>, the stub and the MSI library, sgc-labs/Chappaai#199), which Puddle Jumper's installer carries:
/// THIRD-PARTY-NOTICES.md lists each with its licence and gives the licence's words, and the list covers every crate the programs name.
/// </summary>
public sealed partial class PjVelopackNoticesTests
{
    private const string Heading = "### Rust crates inside Velopack's programs";

    /// <summary>The programs of the vpk package that the installer carries, where the Rust compiler left its source paths.</summary>
    private static readonly string[] Programs = ["update.exe", "update_x64.exe", "stub.exe", "stub_x64.exe"];

    [GeneratedRegex(@"^\| (?<name>[A-Za-z0-9_.-]+) \| (?<version>[0-9][A-Za-z0-9.+-]*) \| (?<licence>[A-Za-z0-9.\- ]+) \| (?<copyright>[^|\r\n]+) \| (?<seen>yes|no) \|\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex TableRow();

    [GeneratedRegex(@"\n## (?![0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex NextTopHeading();

    [GeneratedRegex(@"registry[\\/]src[\\/][^\\/]+[\\/](?<crate>[A-Za-z0-9_+-]+?-[0-9]+\.[0-9]+\.[0-9]+[A-Za-z0-9.+-]*)[\\/]", RegexOptions.CultureInvariant)]
    private static partial Regex CratePath();

    private sealed record Row(string Name, string Version, string Licence, string Copyright, bool Seen)
    {
        public string Id => Name + "-" + Version;
    }

    private static string Section()
    {
        string notices = File.ReadAllText(Repo.File("THIRD-PARTY-NOTICES.md"));
        int start = notices.IndexOf(Heading, StringComparison.Ordinal);
        Assert.True(start >= 0, "the notices have no section for the Rust crates inside Velopack's programs");
        // up to the next top-level heading (the CDLA text holds lines such as "## 1. Provision of the Data": they begin with a number)
        Match next = NextTopHeading().Match(notices, start);
        return notices[start..(next.Success ? next.Index : notices.Length)];
    }

    private static List<Row> Rows(string section) =>
        [.. TableRow().Matches(section).Select(m => new Row(m.Groups["name"].Value, m.Groups["version"].Value, m.Groups["licence"].Value.Trim(), m.Groups["copyright"].Value.Trim(), m.Groups["seen"].Value == "yes"))];

    [Fact]
    public void TheNoticesNameTheVelopackVersionTheCratesCameFrom()
    {
        string section = Section();
        Assert.Contains($"`Cargo.lock` at the tag `{PackFacts.VpkVersion}`", section, StringComparison.Ordinal);
        Assert.Contains("`Update.exe`", section, StringComparison.Ordinal);
        Assert.Contains("`velopack_wix.dll`", section, StringComparison.Ordinal);
        // the count the section states is the count of the table
        Match count = Regex.Match(section, @"(?<n>[0-9]+) in the table below", RegexOptions.CultureInvariant);
        Assert.True(count.Success);
        Assert.Equal(int.Parse(count.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture), Rows(section).Count);
    }

    [Fact]
    public void EveryCrateIsListedOnceWithAVersionALicenceAndACopyrightLine()
    {
        List<Row> rows = Rows(Section());
        Assert.True(rows.Count > 100, $"the table has only {rows.Count} crates");
        Assert.Equal(rows.Count, rows.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Copyright), r.Id));
        // the crates every program here is known to hold (found by their paths in the shipped files)
        foreach (string known in new[] { "ureq", "rustls", "ring", "zip", "zstd-safe", "regex", "flate2", "serde_json", "sha2", "xdialog", "cfb", "log-panics", "simplelog", "windows" })
        {
            Assert.Contains(rows, r => r.Name == known);
        }
        // no e-mail address: the personal-data check stops the file, and an address is not a notice
        Assert.DoesNotMatch(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", Section());
    }

    [Fact]
    public void EveryLicenceUsedHasItsWordsInTheNotices()
    {
        string section = Section();
        List<Row> rows = Rows(section);
        string[] known = ["MIT", "Apache-2.0", "ISC", "BSD-3-Clause", "Zlib", "Unicode-3.0", "CDLA-Permissive-2.0", "Apache-2.0 AND ISC"];
        Assert.All(rows, r => Assert.Contains(r.Licence, known));
        foreach (string licence in rows.Select(r => r.Licence).Distinct(StringComparer.Ordinal))
        {
            string heading = licence switch
            {
                "MIT" => "#### MIT licence",
                "Apache-2.0" => "#### Apache-2.0 licence",
                "Apache-2.0 AND ISC" => "#### ring",
                _ => $"#### {licence} licence (",
            };
            Assert.Contains(heading, section, StringComparison.Ordinal);
        }
        // the texts themselves are in the section, not only named
        Assert.Contains("Permission is hereby granted, free of charge", section, StringComparison.Ordinal);
        Assert.Contains("Apache License\n", section.Replace("\r\n", "\n"), StringComparison.Ordinal);
        Assert.Contains("THE SOFTWARE IS PROVIDED \"AS IS\"", section, StringComparison.Ordinal);
        // the crates under the Apache licence alone are named where its text is
        foreach (Row apache in rows.Where(r => r.Licence == "Apache-2.0"))
        {
            Assert.Contains($"`{apache.Name}`", section, StringComparison.Ordinal);
        }
        // zstd-sys compiles in the Zstandard C library, whose own licence (Meta Platforms) is given
        Assert.Contains("For Zstandard software", section, StringComparison.Ordinal);
    }

    /// <summary>The folder of the pinned vpk package that the NuGet cache holds (restored by <c>dotnet tool restore</c>), or null.</summary>
    internal static string? VpkVendorFolder()
    {
        string? packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (string.IsNullOrWhiteSpace(packages)) { packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages"); }
        string vendor = Path.Combine(packages, "vpk", PackFacts.VpkVersion, "vendor");
        return Directory.Exists(vendor) ? vendor : null;
    }

    [VpkPackageFact]
    public void EveryCrateNamedInTheShippedProgramsIsInTheNoticesAndMarkedSeen()
    {
        string vendor = VpkVendorFolder()!;
        List<Row> rows = Rows(Section());
        Dictionary<string, Row> byId = rows.ToDictionary(r => r.Id, StringComparer.Ordinal);
        int checkedPrograms = 0;
        foreach (string program in Programs)
        {
            string path = Path.Combine(vendor, program);
            Assert.True(File.Exists(path), $"{path} is not in the vpk package");
            string text = Encoding.Latin1.GetString(File.ReadAllBytes(path));
            HashSet<string> found = [.. CratePath().Matches(text).Select(m => m.Groups["crate"].Value)];
            Assert.True(found.Count >= 8, $"{program} names only {found.Count} crates: the compiler's paths were not found");
            foreach (string crate in found)
            {
                Assert.True(byId.TryGetValue(crate, out Row? row), $"{program} holds {crate}, which the notices do not list");
                Assert.True(row!.Seen, $"{crate} is found in {program}, but the notices say it is not");
            }
            checkedPrograms++;
        }
        Assert.Equal(Programs.Length, checkedPrograms);
    }
}

/// <summary>A test that needs the pinned vpk package in the NuGet cache; without it the test is skipped, and says so.</summary>
public sealed class VpkPackageFactAttribute : FactAttribute
{
    public VpkPackageFactAttribute()
    {
        if (PjVelopackNoticesTests.VpkVendorFolder() is null)
        {
            Skip = "needs the vpk tool restored (dotnet tool restore) in the NuGet cache; tests\\check.ps1 -Pack restores it";
        }
    }
}
