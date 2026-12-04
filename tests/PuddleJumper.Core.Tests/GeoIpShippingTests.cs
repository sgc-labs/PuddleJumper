// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Text;
using GeoIpExtract;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The country lists ship only as a whole, with their attribution (docs/geoip-lists.md): the four files together, the manifest exactly their
/// hashes, the entry in THIRD-PARTY-NOTICES.md the same as the one in NOTICE.txt, and none of it listed while nothing ships. The checks
/// run on this checkout (nothing ships yet, so it must be clean) and on made-up checkouts that are wrong in each way.
/// </summary>
public sealed class GeoIpShippingTests
{
    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);
    private const string BundleName = "tor-expert-bundle-windows-x86_64-15.0.3.tar.gz";

    [Fact]
    public void ThisCheckoutShipsTheListsCompleteWithTheirNoticeOrNotAtAll()
    {
        Assert.Empty(GeoIpShipping.Problems(RepoRoot.Path));
    }

    /// <summary>A checkout with only what the checks read: the real git settings and projects, and notices of its own.</summary>
    private static string MiniRoot(TestFolder folder, string notices = "# Third-party notices\n\n| Part | Licence | Chappa'ai | MALP | Puddle Jumper |\n|---|---|---|---|---|\n")
    {
        string root = folder.MakeDirectory("repo");
        _ = folder.MakeDirectory("repo", "assets");   // the tool makes assets\geoip, not the folder above it
        foreach (string relative in new[] { ".gitignore", ".gitattributes", @"src\PuddleJumper.Core\PuddleJumper.Core.csproj", @"src\PuddleJumper.App\PuddleJumper.App.csproj", @"src\PuddleJumper.Publish.targets" })
        {
            string target = Path.Combine(root, relative);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(RepoRoot.Path, relative), target);
        }
        // another app's project, made up: in this app's own repository there is none to copy (the check reads whatever other apps' projects there are)
        string other = Path.Combine(root, "src", "Chappaai.App", "Chappaai.App.csproj");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllText(other, "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
        File.WriteAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md"), notices);
        return root;
    }

    /// <summary>Writes assets\geoip into a checkout the way the owner would: through the tool, from a made-up bundle. Returns the entry line.</summary>
    private static string Ship(TestFolder folder, string root, DateTime? made = null)
    {
        GeoIpFiles pair = GeoIpTestLists.IpFirePair(made ?? Made);
        byte[] bundle = GeoIpExtractTests.Real(pair);
        string path = folder.Combine(BundleName);
        File.WriteAllBytes(path, bundle);
        ExtractOutcome outcome = Extractor.Run(path, Convert.ToHexStringLower(SHA256.HashData(bundle)), Path.Combine(root, "assets", "geoip"));
        Assert.True(outcome.Done, outcome.Message);
        return outcome.Entry;
    }

    private static void AddNotice(string root, string entry, bool heading = true, bool row = true)
    {
        string path = Path.Combine(root, "THIRD-PARTY-NOTICES.md");
        StringBuilder text = new(File.ReadAllText(path));
        if (row) { text.Append("| [Tor's country lists](#tors-country-lists) (`geoip`, `geoip6`) | CC BY-SA 4.0 | no | no | yes |\n"); }
        text.Append('\n');
        if (heading) { text.Append("### Tor's country lists\n\n"); }
        text.Append(entry).Append("\n\nThese are data files, not code.\n");
        File.WriteAllText(path, text.ToString());
    }

    [Fact]
    public void NothingShippedAndNothingListedIsClean()
    {
        using TestFolder folder = new();
        Assert.Empty(GeoIpShipping.Problems(MiniRoot(folder)));
    }

    [Fact]
    public void ListsShippedWithTheirEntryRowAndSectionAreClean()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        AddNotice(root, Ship(folder, root));
        Assert.Empty(GeoIpShipping.Problems(root));
    }

    [Fact]
    public void ListsShippedWithoutTheirEntryFailTheTest()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        _ = Ship(folder, root);
        string problem = Assert.Single(GeoIpShipping.Problems(root), p => p.Contains("does not carry the entry", StringComparison.Ordinal));
        Assert.Contains("THIRD-PARTY-NOTICES.md", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEntryForAnotherVersionOrDateIsNotTheEntryForTheseLists()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        string entry = Ship(folder, root);
        AddNotice(root, entry.Replace("15.0.3", "15.0.2", StringComparison.Ordinal));
        Assert.Contains(GeoIpShipping.Problems(root), p => p.Contains("does not carry the entry", StringComparison.Ordinal));
    }

    [Fact]
    public void ListsShippedWithoutTheSectionOrTheTableRowFailTheTest()
    {
        using TestFolder noHeading = new();
        string root = MiniRoot(noHeading);
        AddNotice(root, Ship(noHeading, root), heading: false);
        Assert.Contains(GeoIpShipping.Problems(root), p => p.Contains("no \"### Tor's country lists\" section", StringComparison.Ordinal));
        using TestFolder noRow = new();
        string other = MiniRoot(noRow);
        AddNotice(other, Ship(noRow, other), row: false);
        Assert.Contains(GeoIpShipping.Problems(other), p => p.Contains("Which app ships what", StringComparison.Ordinal));
    }

    [Fact]
    public void NoticesThatListListsTheAppDoesNotShipFailTheTest()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        AddNotice(root, GeoIpNotice.Entry("15.0.3", Made));
        Assert.Contains(GeoIpShipping.Problems(root), p => p.Contains("which the app does not ship", StringComparison.Ordinal));
    }

    [Fact]
    public void AHalfSetFailsTheTest()
    {
        foreach (string missing in GeoIpShipping.Files)
        {
            using TestFolder folder = new();
            string root = MiniRoot(folder);
            AddNotice(root, Ship(folder, root));
            File.Delete(Path.Combine(root, "assets", "geoip", missing));
            Assert.Contains(GeoIpShipping.Problems(root), p => p.Contains("only some of", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void AnythingElseInTheFolderFailsTheTest()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        AddNotice(root, Ship(folder, root));
        File.WriteAllText(Path.Combine(root, "assets", "geoip", "geoip.old"), "x");
        Assert.Contains(GeoIpShipping.Problems(root), p => p.Contains("geoip.old is not one of the four", StringComparison.Ordinal));
    }

    [Fact]
    public void AListChangedAfterItsManifestWasMadeFailsBecauseTheAppWouldRefuseItsOwnLists()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        AddNotice(root, Ship(folder, root));
        string list = Path.Combine(root, "assets", "geoip", "geoip");
        byte[] bytes = File.ReadAllBytes(list);
        bytes[^3] = (byte)(bytes[^3] == '1' ? '2' : '1');   // one digit of the last range
        File.WriteAllBytes(list, bytes);
        Assert.Contains(GeoIpShipping.Problems(root), p => p.Contains("does not match geoip and geoip6", StringComparison.Ordinal));
    }

    [Fact]
    public void ListsWhoseLicenceHeaderWasEditedAwayFailEvenWithAMatchingManifest()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        AddNotice(root, Ship(folder, root));
        string list = Path.Combine(root, "assets", "geoip", "geoip");
        File.WriteAllText(list, File.ReadAllText(list).Replace("# License:   CC BY-SA 4.0", "# License:   unknown", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(root, "assets", "geoip", "SHA256SUMS"), GeoIpManifest.Write(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(list))), Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, "assets", "geoip", "geoip6"))))));
        Assert.Contains(GeoIpShipping.Problems(root), p => p.Contains("CC BY-SA 4.0", StringComparison.Ordinal));
    }

    [Fact]
    public void AManifestThatIsNotExactlyTheTwoHashesFailsTheTest()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        AddNotice(root, Ship(folder, root));
        File.AppendAllText(Path.Combine(root, "assets", "geoip", "SHA256SUMS"), "# a comment\n");
        Assert.Contains(GeoIpShipping.Problems(root), p => p.Contains("not exactly the two lists", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingGitSettingsFailTheTestSoTheListsCannotBeIgnoredOrRewrittenByGit()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        File.WriteAllText(Path.Combine(root, ".gitignore"), "/*\n");
        File.WriteAllText(Path.Combine(root, ".gitattributes"), "* text=auto\n");
        List<string> problems = GeoIpShipping.Problems(root);
        Assert.Contains(problems, p => p.Contains(".gitignore does not have the line !/assets/geoip/geoip6", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains(".gitattributes does not have the line assets/geoip/geoip binary", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("SHA256SUMS in no fixed line-end form", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectsThatDoNotEmbedThePinOrCopyTheListsFailTheTest()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        File.WriteAllText(Path.Combine(root, "src", "PuddleJumper.Core", "PuddleJumper.Core.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(root, "src", "PuddleJumper.App", "PuddleJumper.App.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(root, "src", "PuddleJumper.Publish.targets"), "<Project />");
        List<string> problems = GeoIpShipping.Problems(root);
        Assert.Contains(problems, p => p.Contains("does not embed assets\\geoip\\SHA256SUMS", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("PuddleJumper.Publish.targets does not copy assets\\geoip\\geoip6 to snowflake\\geoip6", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("does not import PuddleJumper.Publish.targets", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("geoip-NOTICE.txt", StringComparison.Ordinal));
    }

    [Fact]
    public void AnotherAppsProjectThatNamesTheListsFailsTheTest()
    {
        using TestFolder folder = new();
        string root = MiniRoot(folder);
        string chappaai = Path.Combine(root, "src", "Chappaai.App", "Chappaai.App.csproj");
        File.WriteAllText(chappaai, File.ReadAllText(chappaai).Replace("</Project>", "<ItemGroup><None Include=\"..\\..\\assets\\geoip\\geoip\" /></ItemGroup></Project>", StringComparison.Ordinal));
        Assert.Contains(GeoIpShipping.Problems(root), p => p.Contains("Chappaai.App.csproj names assets\\geoip", StringComparison.Ordinal));
    }

    // ---- the ready entry in docs

    [Fact]
    public void TheEntryInTheDocsIsTheOneTheToolWritesAndItsSectionAndRowAreThere()
    {
        string doc = File.ReadAllText(Path.Combine(RepoRoot.Path, "docs", "geoip-lists.md")).Replace("\r\n", "\n", StringComparison.Ordinal);
        string[] lines = doc.Split('\n');
        Assert.Contains(GeoIpNotice.EntryTemplate, lines);
        Assert.Contains(GeoIpShipping.Heading, lines);
        Assert.Contains(lines, l => l.StartsWith(GeoIpShipping.RowStart, StringComparison.Ordinal) && l.Contains("CC BY-SA 4.0", StringComparison.Ordinal));
        Assert.StartsWith(GeoIpNotice.EntryStart, GeoIpNotice.EntryTemplate.Replace("{version}", "x", StringComparison.Ordinal), StringComparison.Ordinal);
    }
}
