// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using GeoIpExtract;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// What must be true of a checkout for the country lists to ship (docs/geoip-lists.md): all four files or none; the manifest is exactly
/// their hashes; they are lists the proxy can read with the licence header expected; the notice carries the entry; THIRD-PARTY-NOTICES.md
/// carries the same entry (and, when nothing ships, none); the git settings keep them byte for byte; and the projects that embed the pin
/// and copy the files say so. Returns what is wrong, as sentences, so a test can say which.
/// </summary>
internal static partial class GeoIpShipping
{
    public static readonly string[] Files = ["geoip", "geoip6", "SHA256SUMS", "NOTICE.txt"];

    /// <summary>The heading and the table row THIRD-PARTY-NOTICES.md must have while the lists ship.</summary>
    public const string Heading = "### Tor's country lists";

    public const string RowStart = "| [Tor's country lists](#tors-country-lists)";

    /// <summary>Everything wrong with the checkout at <paramref name="root"/>, or an empty list.</summary>
    public static List<string> Problems(string root)
    {
        List<string> problems = [];
        string dir = Path.Combine(root, "assets", "geoip");
        bool[] there = [.. Files.Select(f => File.Exists(Path.Combine(dir, f)))];
        string notices = Read(Path.Combine(root, "THIRD-PARTY-NOTICES.md"));
        if (Directory.Exists(dir))
        {
            foreach (string stray in Directory.GetFiles(dir).Select(f => Path.GetFileName(f)!).Where(f => !Files.Contains(f, StringComparer.Ordinal)))
            {
                problems.Add($"assets\\geoip\\{stray} is not one of the four files that ship");
            }
        }
        if (there.Any(t => t) && !there.All(t => t))
        {
            problems.Add("assets\\geoip has only some of geoip, geoip6, SHA256SUMS and NOTICE.txt: all four ship together, or none");
        }
        else if (there.All(t => t)) { ShippedProblems(root, dir, notices, problems); }
        else if (notices.Contains(NoticeStart, StringComparison.Ordinal) || notices.Contains(Heading, StringComparison.Ordinal) || notices.Contains(RowStart, StringComparison.Ordinal))
        {
            problems.Add("THIRD-PARTY-NOTICES.md lists Tor's country lists, which the app does not ship");
        }
        GitProblems(root, problems);
        WiringProblems(root, problems);
        return problems;
    }

    private const string NoticeStart = "Tor's country lists (`geoip`";

    private static void ShippedProblems(string root, string dir, string notices, List<string> problems)
    {
        byte[] four = File.ReadAllBytes(Path.Combine(dir, "geoip")), six = File.ReadAllBytes(Path.Combine(dir, "geoip6"));
        GeoIpPin? pin = GeoIpManifest.Parse(File.ReadAllText(Path.Combine(dir, "SHA256SUMS")));
        if (pin is null) { problems.Add("assets\\geoip\\SHA256SUMS is not exactly the two lists' SHA-256 values"); }
        else if (pin.V4Sha256 != Sha(four) || pin.V6Sha256 != Sha(six)) { problems.Add("assets\\geoip\\SHA256SUMS does not match geoip and geoip6 as they are now: the app would refuse its own lists"); }
        if (GeoIpLists.Problem(four, v6: false) is { } badFour) { problems.Add($"geoip {badFour}"); }
        if (GeoIpLists.Problem(six, v6: true) is { } badSix) { problems.Add($"geoip6 {badSix}"); }
        if (GeoIpLicence.Problem(four) is { } licenceFour) { problems.Add($"geoip {licenceFour}"); }
        if (GeoIpLicence.Problem(six) is { } licenceSix) { problems.Add($"geoip6 {licenceSix}"); }
        DateTime? made = GeoIpLists.GeneratedOn(four);
        if (made is null || made != GeoIpLists.GeneratedOn(six)) { problems.Add("the two lists do not both say when they were made, at the same time"); }

        string notice = File.ReadAllText(Path.Combine(dir, "NOTICE.txt")).Replace("\r\n", "\n", StringComparison.Ordinal);
        string[] entries = [.. notice.Split('\n').Where(l => l.StartsWith(GeoIpNotice.EntryStart, StringComparison.Ordinal))];
        if (entries.Length != 1) { problems.Add($"NOTICE.txt has {entries.Length} entry lines, not one"); return; }
        string entry = entries[0];
        Match version = Version().Match(entry);
        if (!version.Success || made is null || entry != GeoIpNotice.Entry(version.Groups[1].Value, made.Value)) { problems.Add("NOTICE.txt's entry is not the one the tool writes for these lists (version and date)"); }
        if (pin is not null && (!notice.Contains(pin.V4Sha256, StringComparison.Ordinal) || !notice.Contains(pin.V6Sha256, StringComparison.Ordinal))) { problems.Add("NOTICE.txt does not name the lists' SHA-256 values"); }

        string normalised = notices.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!normalised.Split('\n').Contains(entry)) { problems.Add("THIRD-PARTY-NOTICES.md does not carry the entry from assets\\geoip\\NOTICE.txt, as it is, on a line of its own: the lists may not ship without their attribution"); }
        if (!normalised.Split('\n').Contains(Heading)) { problems.Add($"THIRD-PARTY-NOTICES.md has no \"{Heading}\" section"); }
        if (!normalised.Split('\n').Any(l => l.StartsWith(RowStart, StringComparison.Ordinal) && l.Contains("CC BY-SA 4.0", StringComparison.Ordinal))) { problems.Add($"THIRD-PARTY-NOTICES.md has no \"What Puddle Jumper ships\" row starting {RowStart}"); }
    }

    private static void GitProblems(string root, List<string> problems)
    {
        string ignore = Read(Path.Combine(root, ".gitignore")).Replace("\r\n", "\n", StringComparison.Ordinal);
        string[] ignoreLines = ignore.Split('\n');
        foreach (string line in new[] { "!/assets/geoip/", "/assets/geoip/*", "!/assets/geoip/geoip", "!/assets/geoip/geoip6", "!/assets/geoip/SHA256SUMS", "!/assets/geoip/NOTICE.txt", "!/tools/GeoIpExtract/", "!/tools/GeoIpExtract/**" })
        {
            if (!ignoreLines.Contains(line)) { problems.Add($".gitignore does not have the line {line}"); }
        }
        string[] attributes = Read(Path.Combine(root, ".gitattributes")).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        foreach (string line in new[] { "assets/geoip/geoip binary", "assets/geoip/geoip6 binary" })
        {
            if (!attributes.Contains(line)) { problems.Add($".gitattributes does not have the line {line}: the lists would be changed on checkout and no longer match their hash"); }
        }
        if (!attributes.Any(l => l.StartsWith("assets/geoip/SHA256SUMS ", StringComparison.Ordinal) && l.Contains("eol=lf", StringComparison.Ordinal))) { problems.Add(".gitattributes keeps SHA256SUMS in no fixed line-end form"); }
    }

    private static void WiringProblems(string root, List<string> problems)
    {
        string core = Read(Path.Combine(root, "src", "PuddleJumper.Core", "PuddleJumper.Core.csproj"));
        if (!core.Contains(@"Include=""..\..\assets\geoip\SHA256SUMS""", StringComparison.Ordinal) || !core.Contains(@"LogicalName=""" + GeoIpManifest.ResourceName + @"""", StringComparison.Ordinal))
        {
            problems.Add($"PuddleJumper.Core.csproj does not embed assets\\geoip\\SHA256SUMS as {GeoIpManifest.ResourceName}: the build would carry no pin");
        }
        // one place owns the copy: PuddleJumper.Publish.targets, which the app's project imports; the project itself copies no list
        string app = Read(Path.Combine(root, "src", "PuddleJumper.App", "PuddleJumper.App.csproj"));
        string targets = Read(Path.Combine(root, "src", "PuddleJumper.Publish.targets"));
        foreach ((string from, string to) in new[] { ("geoip", @"snowflake\geoip"), ("geoip6", @"snowflake\geoip6"), ("NOTICE.txt", @"snowflake\geoip-NOTICE.txt") })
        {
            if (!targets.Contains($@"Include=""$(PjGeoIpFolder){from}"" Link=""{to}""", StringComparison.Ordinal)) { problems.Add($"PuddleJumper.Publish.targets does not copy assets\\geoip\\{from} to {to}, where the helper looks"); }
        }
        if (!app.Contains(@"Project=""..\PuddleJumper.Publish.targets""", StringComparison.Ordinal)) { problems.Add("PuddleJumper.App.csproj does not import PuddleJumper.Publish.targets, which copies the lists"); }
        if (app.Contains(@"Link=""snowflake\geo", StringComparison.Ordinal)) { problems.Add("PuddleJumper.App.csproj copies the lists itself: PuddleJumper.Publish.targets is the one place that does"); }
        string src = Path.Combine(root, "src");
        if (Directory.Exists(src))
        {
            foreach (string project in Directory.GetFiles(src, "*.csproj", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(project);
                if (name is "PuddleJumper.Core.csproj" or "PuddleJumper.App.csproj") { continue; }
                if (Read(project).Contains(@"assets\geoip", StringComparison.Ordinal)) { problems.Add($"{name} names assets\\geoip: only Puddle Jumper ships the lists, and PuddleJumper.Core embeds the pin"); }
            }
        }
    }

    private static string Read(string path) => File.Exists(path) ? File.ReadAllText(path) : string.Empty;

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    [GeneratedRegex(@"from the Tor Expert Bundle (\S+?), converted", RegexOptions.CultureInvariant)]
    private static partial Regex Version();
}
