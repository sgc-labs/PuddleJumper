// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>
/// The status page the real Go host writes (captured from snowflake\sgc-snowflake.exe in its test-run mode, nothing leaving the
/// PC), read by the C# parser. If either side changes a name, a label or a number format, this fails.
/// To refresh: run the host with `-console -config <conf>` (conf as in snowflake\host\testdata\chappaai-written-testrun.conf with
/// Enabled=1, Capacity=2, CapGB=1, CapDay=5), fetch /metrics with "Authorization: Bearer" and the key in data\status.key beside that conf,
/// keep the sgc_snowflake_ and tor_snowflake_proxy lines.
/// </summary>
public sealed class HostGoldenPageTests
{
    private static string Page(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", $"host-metrics-{name}.txt"));

    [Fact]
    public void AStartingHostsRealPageIsRead()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(Page("running"));
        Assert.Equal(ProxyState.Starting, r.State);          // a fresh run starts before it polls
        Assert.Equal(0, r.ClientsNow);
        Assert.Equal("unknown", r.NatType);
        Assert.Null(r.BrokerOk);                             // -1 before the first poll
        Assert.Null(r.BridgeOk);
        Assert.Equal(1_000_000, r.CapKB);                    // CapGB=1 is 1,000,000 KB, written by Go as 1e+06
        Assert.Equal(1, r.Starts);
        Assert.False(string.IsNullOrEmpty(r.Version));
        Assert.NotNull(r.PeriodStart);
        Assert.Equal(0, r.DayKB);
        Assert.Equal(0, r.DayConnections);
    }

    [Fact]
    public void TheFingerprintOfTheSettingsTheHostTookIsRead()
    {
        Assert.Equal("0483c6899acc30ff3323106f83840b93cde5c7cad4142ab2ca773eb297b53834", SnowflakeMetrics.Parse(Page("off")).SettingsSha256);
        Assert.Equal(64, SnowflakeMetrics.Parse(Page("running")).SettingsSha256.Length);
    }

    [Theory]
    [InlineData("sgc_snowflake_settings{sha256=\"ABC\"} 1")]                                                                   // not 64 lowercase hex digits
    [InlineData("sgc_snowflake_settings{sha256=\"0483c6899acc30ff3323106f83840b93cde5c7cad4142ab2ca773eb297b53834\"} 0")]   // not the current one
    [InlineData("sgc_snowflake_settings 1")]                                                                                   // no fingerprint
    public void AFingerprintThatIsNotOneIsIgnored(string line)
    {
        Assert.Equal(string.Empty, SnowflakeMetrics.Parse("sgc_snowflake_state{state=\"running\"} 1\n" + line + "\n").SettingsSha256);
    }

    [Fact]
    public void ASwitchedOffHostsRealPageIsRead()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(Page("off"));
        Assert.Equal(ProxyState.Off, r.State);
        Assert.Equal(0, r.ClientsNow);
    }

    [Theory]
    [InlineData("running", "Starting up")]
    [InlineData("off", "Switched off")]
    [InlineData("nat-open", "Ready to share")]
    [InlineData("nat-moderate", "Ready to share")]
    [InlineData("nat-strict", "Ready to share")]
    public void TheRealPagesGiveTheSentencesThePersonSees(string page, string headline)
    {
        Assert.Equal(headline, SnowflakeSummary.Of(SnowflakeMetrics.Parse(Page(page))).Headline);
    }

    // The three pages are what the host's own listener and metrics page write when the proxy library reports each NAT type it can
    // (proxy/lib/snowflake.go v2.15.4 lines 1001, 1017, 1021): the host passes the library's word through, and the C# must understand it.
    // The old tests used made-up "restricted" and "unrestricted", which the library no longer says, so the warning never showed.
    [Theory]
    [InlineData("nat-open", "open", NetworkReach.EveryKind)]
    [InlineData("nat-moderate", "moderate", NetworkReach.FewerKinds)]
    [InlineData("nat-strict", "strict", NetworkReach.FewerKinds)]
    [InlineData("running", "unknown", NetworkReach.NotKnown)]
    public void TheRealPagesSayWhatTheLibrarySaysAboutTheNetwork(string page, string nat, NetworkReach reach)
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(Page(page));
        Assert.Equal(nat, r.NatType);
        Assert.Equal(reach, r.Reach);
        Assert.Contains($"sgc_snowflake_nat_type{{type=\"{nat}\"}} 1", Page(page), StringComparison.Ordinal);   // the page really says it
    }

    // ---- where the connections came from ----
    // host-metrics-countries.txt is the page the host's own page code writes after 88 connections have ended (40 from IR, 25 RU, 17 CN, 2 US, 1 EU, 3 not known),
    // made by feeding the proxy library's own EventOnProxyConnectionOver{Country} through the host's real registry and handler in a throwaway Go test that is
    // not kept (not a live run on the network, which was not done). The numbers are the ones fed in, so a parser that adds, drops or shifts any fails here.

    [Fact]
    public void CountryCountsAreExactAndAddUpToTheDayTotal()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(Page("countries"));
        Assert.Equal(
            [new CountryCount("??", 3), new CountryCount("CN", 17), new CountryCount("EU", 1), new CountryCount("IR", 40), new CountryCount("RU", 25), new CountryCount("US", 2)],
            r.Countries);
        Assert.Equal(88, r.Countries.Sum(c => c.Connections));
        Assert.Equal(88, r.DayConnections);                      // the page's own total agrees with the countries added up
    }

    [Fact]
    public void TheCountrySentenceUsesNamesNotCodes()
    {
        string s = CountryNames.Sentence(SnowflakeMetrics.Parse(Page("countries")).Countries);
        Assert.Equal("Since sharing last started, connections have come from 5 countries, most from Iran, Russia and China. Some came from places that are not known.", s);
        Assert.DoesNotContain("??", s, StringComparison.Ordinal);
        Assert.DoesNotContain("IR", s, StringComparison.Ordinal);
    }

    [Fact]
    public void ARealPageWithNoCountryLinesGivesNothingToSay()
    {
        foreach (string name in new[] { "running", "off", "nat-open" })
        {
            SnowflakeReading r = SnowflakeMetrics.Parse(Page(name));
            Assert.Empty(r.Countries);
            Assert.Equal(string.Empty, CountryNames.Sentence(r.Countries));
        }
    }

    [Fact]
    public void AChangedCountryLineChangesTheReading()
    {
        // this fails if the parser ignored the number (or the label) and read a fixed or neighbouring one
        string page = Page("countries").Replace("{country=\"IR\"} 40", "{country=\"IR\"} 41", StringComparison.Ordinal);
        Assert.NotEqual(Page("countries"), page);
        Assert.Equal(41, SnowflakeMetrics.Parse(page).Countries.Single(c => c.Code == "IR").Connections);
        string swapped = Page("countries").Replace("{country=\"IR\"} 40", "{country=\"IQ\"} 40", StringComparison.Ordinal);
        IReadOnlyList<CountryCount> c = SnowflakeMetrics.Parse(swapped).Countries;
        Assert.DoesNotContain(c, x => x.Code == "IR");
        Assert.Equal(40, c.Single(x => x.Code == "IQ").Connections);
    }

    [Fact]
    public void TheCountryLabelSetIsTheOneThePageAndTheHostFactsFileSay()
    {
        // the page: every country line has exactly one label, "country"
        string[] lines = [.. Page("countries").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("tor_snowflake_proxy_connections_total", StringComparison.Ordinal))];
        Assert.Equal(6, lines.Length);
        Assert.All(lines, l => Assert.Matches("^tor_snowflake_proxy_connections_total\\{country=\"[A-Z?]{2}\"\\} [0-9]+$", l));
        // the facts file the label set was checked against names the same series and label
        string facts = File.ReadAllText(Path.Combine(RepoRoot.Path, "docs", "proxy-host-facts.md"));
        Assert.Contains("tor_snowflake_proxy_connections_total{country=\"XX\"}", facts, StringComparison.Ordinal);
        Assert.Contains("`day_connections` and `month_connections` count client connections that have **ended**", facts, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryChappaaiSeriesTheParserReadsIsOnTheRealPage()
    {
        string page = Page("running");
        foreach (string series in new[]
        {
            "sgc_snowflake_info", "sgc_snowflake_clients", "sgc_snowflake_nat_type", "sgc_snowflake_broker_ok",
            "sgc_snowflake_bridge_ok", "sgc_snowflake_state", "sgc_snowflake_month_kb", "sgc_snowflake_day_kb",
            "sgc_snowflake_day_connections", "sgc_snowflake_month_connections", "sgc_snowflake_period_start_seconds",
            "sgc_snowflake_cap_kb", "sgc_snowflake_proxy_starts", "sgc_snowflake_totals_since_seconds",
        })
        {
            Assert.Contains(series, page, StringComparison.Ordinal);
        }
    }

    // ---- when counting began ----
    // The line was added to each page by hand, in the form the host writes it for new totals (checked against the page the rebuilt program wrote in a
    // console run with TestRun=1, nothing leaving the PC). The times are chosen: some hours or days after each page's period started, as on a PC set up part-way through one.

    [Theory]
    [InlineData("running")]
    [InlineData("off")]
    [InlineData("nat-open")]
    [InlineData("nat-moderate")]
    [InlineData("nat-strict")]
    [InlineData("countries")]
    public void EveryRealPageSaysWhenItsTotalsWereMade(string name)
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(Page(name));
        Assert.NotNull(r.TotalsSince);
        Assert.True(r.TotalsSince > r.PeriodStart);
    }

    [Fact]
    public void TotalsMadeAfterThePeriodStartedNameTheirOwnDay()
    {
        // the countries page: a period that started on 1 Dec (midnight at UTC+10, 30 Nov 14:00 UTC), totals made on 5 Dec
        SnowflakeReading r = SnowflakeMetrics.Parse(Page("countries"));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1796452200), r.TotalsSince);
        Assert.Equal("Connections " + SnowflakeSummary.Together("since " + r.TotalsSince!.Value.ToLocalTime().ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture)), SnowflakeSummary.Figures(r)[1].Label);
    }

    [Fact]
    public void AnOlderPageWithoutTotalsSinceStillGivesStart()
    {
        // the 0.8.0 beta's program writes no such line, and 0.9.0 still drives it until Update Snowflake is pressed
        string beta = string.Join('\n', Page("running").Split('\n').Where(l => !l.Contains("sgc_snowflake_totals_since_seconds", StringComparison.Ordinal)));
        Assert.DoesNotContain("totals_since", beta, StringComparison.Ordinal);
        SnowflakeReading r = SnowflakeMetrics.Parse(beta);
        Assert.Null(r.TotalsSince);
        Assert.NotNull(r.PeriodStart);
        Assert.Equal("Connections " + SnowflakeSummary.Together("since " + r.PeriodStart!.Value.ToLocalTime().ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture)), SnowflakeSummary.Figures(r)[1].Label);
        Assert.Equal("Starting up", SnowflakeSummary.Of(r).Headline);
    }
}
