// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The draft store listing (<c>docs/puddle-jumper-store-listing.md</c>) keeps the decision of issue sgc-labs/Chappaai#234: Snowflake is said where it helps, in the descriptions and the tags; the name stays
/// Puddle Jumper; "official" is never said; the sentence that the Tor Project does not make or endorse it stays; and "proxy" is said only in the one tag the file's rules allow.
/// </summary>
public sealed class PjStoreListingTests
{
    private static readonly string Text = File.ReadAllText(Repo.File("docs/puddle-jumper-store-listing.md")).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The text under a "## " heading, up to the next "## " heading or rule.</summary>
    private static string Section(string heading)
    {
        int start = Text.IndexOf("\n## " + heading + "\n", StringComparison.Ordinal);
        Assert.True(start >= 0, "the listing has no section '" + heading + "'");
        start = Text.IndexOf('\n', start + 1) + 1;
        int end = Text.IndexOf("\n## ", start, StringComparison.Ordinal);
        return Text[start..(end < 0 ? Text.Length : end)].Trim();
    }

    private static string[] Tags => [.. Section("Tags / keywords").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>What a person reads as the listing: the name, the one line, both descriptions and the tags.</summary>
    private static string Listing => string.Join("\n", Section("Name"), Section("One line (about 80 characters)"), Section("Short description (about 250 characters)"), Section("Long description"), string.Join(", ", Tags));

    [Fact]
    public void SnowflakeIsSaidInBothDescriptionsAndTheTagsAndTheNameStaysPuddleJumper()
    {
        Assert.Equal("Puddle Jumper", Section("Name"));
        Assert.Contains("Snowflake", Section("Short description (about 250 characters)"), StringComparison.Ordinal);
        Assert.Contains("Snowflake", Section("Long description"), StringComparison.Ordinal);
        Assert.Contains("Snowflake", Tags);
        Assert.Contains("Tor", Tags);
    }

    [Fact]
    public void ItNeverSaysOfficialOrStargateAndKeepsTheSentenceThatTheTorProjectDoesNotMakeIt()
    {
        Assert.DoesNotMatch(new Regex(@"\bofficial", RegexOptions.IgnoreCase), Listing);
        Assert.DoesNotContain("Stargate", Listing, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Not made by the Tor Project.", Section("Short description (about 250 characters)"), StringComparison.Ordinal);
        Assert.Contains("Puddle Jumper is not made, endorsed or supported by the Tor Project.", Section("Long description"), StringComparison.Ordinal);
    }

    [Fact]
    public void ProxyIsSaidOnlyInTheOneTagTheRulesAllow()
    {
        Regex proxy = new(@"\bprox(y|ies)\b", RegexOptions.IgnoreCase);
        foreach (string heading in new[] { "One line (about 80 characters)", "Short description (about 250 characters)", "Long description" })
        {
            Assert.DoesNotMatch(proxy, Section(heading));
        }
        Assert.Equal(["Snowflake proxy"], Tags.Where(t => proxy.IsMatch(t)));
        Assert.Contains("the one exception is the tag \"Snowflake proxy\"", Text, StringComparison.Ordinal);   // and the rules at the top of the file say so
    }

    /// <summary>
    /// The part of sgc-labs/Chappaai#234 left for the redesign: About and the setup notice say Snowflake too, in the places a person reads more (About's small print, and the notice's "Exactly what is shared"),
    /// while the lines on show keep plain words, and About keeps the sentence that the Tor Project does not make or endorse it.
    /// </summary>
    [Fact]
    public void AboutsSmallPrintAndTheNoticesWholeAccountSaySnowflakeAndTheLinesOnShowKeepPlainWords()
    {
        Assert.Contains("Snowflake", AboutWindow.SnowflakeText, StringComparison.Ordinal);
        Assert.Contains("not made by or endorsed by the Tor Project", AboutWindow.SnowflakeText, StringComparison.Ordinal);
        foreach (bool battery in new[] { true, false })
        {
            Assert.Contains(SetupNotice.ParagraphsFor(battery), p => p.Contains("Snowflake", StringComparison.Ordinal) && p.Contains("not made by the Tor Project", StringComparison.Ordinal));
        }
        Assert.All(SetupNotice.Lines, line => Assert.DoesNotContain("Snowflake", line, StringComparison.Ordinal));
        Assert.DoesNotMatch(new Regex(@"\bofficial", RegexOptions.IgnoreCase), AboutWindow.SnowflakeText + string.Join(" ", SetupNotice.ParagraphsFor(true)));
    }
}
