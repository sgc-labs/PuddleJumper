// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>What the person is told about the proxy's country lists, and when there is a button for it.</summary>
public sealed class GeoIpReportTests
{
    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
    private static readonly SnowflakeSettings Named = new(10, 12000, 0, 1, false, true, GeoIP: true, GeoIPv6: true);
    private static readonly SnowflakeSettings Unnamed = new(10, 12000, 0, 1, false, true);

    private static byte[] Head(bool v6, DateTime? made) => GeoIpTestLists.Make(v6, made).AsSpan(0, GeoIpLists.HeaderBytes).ToArray();

    private static GeoIpReport Of(SnowflakeSettings? settings, DateTime? four, DateTime? six, GeoIpFiles? available, DateTime? now = null, bool missing = false) =>
        GeoIpReport.Of(settings, missing ? null : Head(false, four), missing ? null : Head(true, six), available, now ?? Now);

    [Fact]
    public void ADateIsWrittenInThePcsLanguageAsTheTotalsAre()
    {
        System.Globalization.CultureInfo was = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
            Assert.Equal("Puddle Jumper's list of countries is from " + Made.ToString("d MMM yyyy", new System.Globalization.CultureInfo("fr-FR")) + ".", Of(Named, Made, Made, null).Sentence);
            Assert.DoesNotContain("Nov", Of(Named, Made, Made, null).Sentence, StringComparison.Ordinal);   // French for November is not "Nov"
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = was; }
    }

    [Fact]
    public void ARecentListIsCurrentAndSaysWhenItWasMadeAndHasNoButton()
    {
        GeoIpReport r = Of(Named, Made, Made, null);
        Assert.Equal(GeoIpState.Current, r.State);
        Assert.Equal(Made, r.Generated);
        Assert.Equal("Puddle Jumper's list of countries is from 13 Nov 2026.", r.Sentence);
        Assert.False(r.Fixable);
        Assert.Equal(string.Empty, r.ButtonText);
    }

    [Fact]
    public void ListsThatSayNothingOfTheirAgeAreCurrentAndNeverCalledOld()
    {
        GeoIpReport r = Of(Named, null, null, null, now: Now.AddYears(5));
        Assert.Equal(GeoIpState.Current, r.State);
        Assert.Null(r.Generated);
        Assert.Equal("Puddle Jumper has a list of countries.", r.Sentence);
        Assert.Equal(GeoIpState.Current, Of(Named, Made, null, null, now: Now.AddYears(5)).State);   // one list undated: the pair's age is not known
    }

    [Fact]
    public void AListOlderThanSixMonthsIsOldAndWithNoNewerOneThereIsNothingToPress()
    {
        DateTime just = Made.AddDays(180), over = Made.AddDays(181);
        Assert.Equal(GeoIpState.Current, Of(Named, Made, Made, null, now: just).State);
        GeoIpReport r = Of(Named, Made, Made, null, now: over);
        Assert.Equal(GeoIpState.Old, r.State);
        Assert.Equal("Puddle Jumper's list of countries is from 13 Nov 2026, so it may be out of date.", r.Sentence);
        Assert.False(r.Fixable);   // a problem that cannot be fixed here is not shown as one that can
        Assert.Equal(string.Empty, r.ButtonText);
    }

    [Fact]
    public void AnOlderOfTheTwoListsDecidesTheAge()
    {
        Assert.Equal(Made, Of(Named, Made.AddDays(30), Made, null).Generated);
        Assert.Equal(Made, Of(Named, Made, Made.AddDays(30), null).Generated);
    }

    [Fact]
    public void ANewerPairThatCanBeHadMakesAnUpdateWithAButton()
    {
        GeoIpReport r = Of(Named, Made, Made, GeoIpTestLists.Pair(Made.AddDays(40)));
        Assert.Equal(GeoIpState.UpdateAvailable, r.State);
        Assert.True(r.Fixable);
        Assert.Equal("Update the list of countries", r.ButtonText);
        Assert.Equal("A newer list of countries is ready (Puddle Jumper's is from 13 Nov 2026).", r.Sentence);
        Assert.Equal(GeoIpState.UpdateAvailable, Of(Named, Made, Made, GeoIpTestLists.Pair(Made.AddDays(40)), now: Made.AddYears(2)).State);   // an update beats "old"
    }

    [Fact]
    public void APairThatIsNotNewerOrSaysNothingOfItsAgeIsNotAnUpdate()
    {
        Assert.Equal(GeoIpState.Current, Of(Named, Made, Made, GeoIpTestLists.Pair(Made)).State);
        Assert.Equal(GeoIpState.Current, Of(Named, Made, Made, GeoIpTestLists.Pair(Made.AddDays(-5))).State);
        Assert.Equal(GeoIpState.Current, Of(Named, Made, Made, GeoIpTestLists.Pair(null)).State);
    }

    [Fact]
    public void ADatedPairThatCanBeHadIsAnUpdateToListsThatSayNothingOfTheirAge()
    {
        Assert.Equal(GeoIpState.UpdateAvailable, Of(Named, null, null, GeoIpTestLists.Pair(Made)).State);
        Assert.Equal("A newer list of countries is ready.", Of(Named, null, null, GeoIpTestLists.Pair(Made)).Sentence);
    }

    [Fact]
    public void NoListsMeansTheProxyWorksTheSameButCannotSayWhichCountriesAndHasAButtonOnlyWhenListsCanBeHad()
    {
        GeoIpReport none = Of(Unnamed, null, null, null, missing: true);
        Assert.Equal(GeoIpState.NotThere, none.State);
        Assert.Equal("Puddle Jumper has no list of countries, so it cannot tell which countries the people it helps are in. It works the same without one.", none.Sentence);
        Assert.False(none.Fixable);
        GeoIpReport fixable = Of(Unnamed, null, null, GeoIpTestLists.Pair(Made), missing: true);
        Assert.True(fixable.Fixable);
        Assert.Equal("Add the list of countries", fixable.ButtonText);
    }

    [Fact]
    public void ASettingsFileThatDoesNotNameBothListsOrFilesThatAreNotThereMeanNoLists()
    {
        Assert.Equal(GeoIpState.NotThere, Of(Unnamed, Made, Made, null).State);                              // files, but not named: the proxy does not use them
        Assert.Equal(GeoIpState.NotThere, Of(Named with { GeoIPv6 = false }, Made, Made, null).State);       // the proxy needs both
        Assert.Equal(GeoIpState.NotThere, Of(Named, Made, Made, null, missing: true).State);
        Assert.Equal(GeoIpState.NotThere, Of(null, Made, Made, null).State);                                  // a settings file that could not be read
        Assert.Equal(GeoIpState.NotThere, GeoIpReport.Of(Named, Head(false, Made), null, null, Now).State);
    }

    [Fact]
    public void FilesThatDoNotStartLikeAListAreUnreadableAndSaySoWithoutBlamingTheOwner()
    {
        GeoIpReport r = GeoIpReport.Of(Named, Encoding.ASCII.GetBytes("<html>not a list</html>\n"), Head(true, Made), GeoIpTestLists.Pair(Made), Now);
        Assert.Equal(GeoIpState.Unreadable, r.State);
        Assert.Equal("Puddle Jumper's list of countries could not be read, so it cannot tell which countries the people it helps are in. It works the same without one.", r.Sentence);
        Assert.True(r.Fixable);
        Assert.Equal("Add the list of countries", r.ButtonText);
        Assert.False(GeoIpReport.Of(Named, Head(false, Made), [], null, Now).Fixable);
        Assert.Equal(GeoIpState.Unreadable, GeoIpReport.Of(Named, Head(false, Made), [], null, Now).State);
        Assert.Equal(GeoIpState.Unreadable, GeoIpReport.Of(Named, Head(true, Made), Head(true, Made), null, Now).State);   // an IPv6 list where the IPv4 one belongs
    }

    [Fact]
    public void NoSentenceHasAPathAFileNameOrAJargonWord()
    {
        List<GeoIpReport> all =
        [
            Of(Named, Made, Made, null), Of(Named, null, null, null), Of(Named, Made, Made, null, now: Made.AddYears(1)), Of(Named, Made, Made, GeoIpTestLists.Pair(Made.AddDays(5))),
            Of(Unnamed, null, null, null, missing: true), GeoIpReport.Of(Named, [1], [1], null, Now),
        ];
        foreach (GeoIpReport r in all)
        {
            foreach (string bad in new[] { "geoip", "\\", "GeoIP", "IPv", "file", "folder", "service", "hash" })
            {
                Assert.DoesNotContain(bad, r.Headline + r.Sentence + r.ButtonText, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(GeoIpState.NotThere, false, "Not counting which countries people connect from.")]
    [InlineData(GeoIpState.Unreadable, false, "Not counting which countries people connect from.")]
    [InlineData(GeoIpState.Current, true, "Counting which countries people connect from.")]
    [InlineData(GeoIpState.Old, true, "Counting which countries people connect from.")]
    [InlineData(GeoIpState.UpdateAvailable, true, "Counting which countries people connect from.")]
    public void TheHeadlineSaysPlainlyWhetherItCountsByCountryAndColourIsNotNeededToTellFromTheWords(GeoIpState state, bool on, string headline)
    {
        GeoIpReport r = new(state, state is GeoIpState.NotThere or GeoIpState.Unreadable ? null : Made, Fixable: false);
        Assert.Equal(on, r.CountsOn);
        Assert.Equal(headline, r.Headline);
    }

    [Fact]
    public void TheHeadlineIsAFactAndNotASettingSoItNeverSaysOnOrOff()
    {
        // Settings shows it with no switch beside it (issue #50): "on" or "off" there reads as a switch that is missing
        foreach (string line in new[] { GeoIpReport.CountingLine, GeoIpReport.NotCountingLine })
        {
            string[] words = line.TrimEnd('.').Split(' ');
            Assert.DoesNotContain("on", words, StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain("off", words, StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain("setting", line, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void CountsAreOnOnlyWhenTheProxyItselfHasAListItCanReadWhateverCanBeOffered()
    {
        Assert.False(Of(Unnamed, null, null, GeoIpTestLists.Pair(Made)).CountsOn);                       // not named in the settings
        Assert.False(Of(Named, Made, Made, null, missing: true).CountsOn);                                 // named but not there
        Assert.True(Of(Named, Made, Made, GeoIpTestLists.Pair(Made.AddDays(9))).CountsOn);                 // there, and a newer one is ready
    }

    [Fact]
    public async Task TheReadLooksOnlyAtTheStartOfEachFileAndOnlyWhenTheSettingsNameThem()
    {
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made) };
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, @"C:\ProgramData\SGC Labs\Snowflake", "SgcSnowflake", delay: (_, _) => Task.CompletedTask, random: _ => 1, geoIp: pc);
        Dictionary<string, System.Text.Json.JsonElement> args = new()
        {
            ["userSid"] = System.Text.Json.JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = System.Text.Json.JsonSerializer.SerializeToElement(10), ["capGB"] = System.Text.Json.JsonSerializer.SerializeToElement(0),
            ["capDay"] = System.Text.Json.JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = System.Text.Json.JsonSerializer.SerializeToElement(false),
        };
        ElevatedResult done = await ElevatedRunner.RunAsync(setup, new ElevatedRequest(SnowflakeSetup.OperationName, args, "1"), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(done.Done);
        GeoIpReport r = GeoIpReport.Read(pc, @"C:\ProgramData\SGC Labs\Snowflake", pc.Settings(), null, Now);
        Assert.Equal(GeoIpState.Current, r.State);
        Assert.Equal(Made, r.Generated);
        GeoIpReport unnamed = GeoIpReport.Read(pc, @"C:\ProgramData\SGC Labs\Snowflake", Unnamed, null, Now);
        Assert.Equal(GeoIpState.NotThere, unnamed.State);
        Assert.Equal(GeoIpState.NotThere, GeoIpReport.Read(pc, @"C:\ProgramData\SGC Labs\Snowflake", null, null, Now).State);
    }
}
