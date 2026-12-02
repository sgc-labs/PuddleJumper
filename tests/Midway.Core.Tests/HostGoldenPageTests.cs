// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Midway.Core.Tests;

/// <summary>
/// The status page the real Go host writes (captured from snowflake\midway-snowflake.exe in its test-run mode, nothing leaving the
/// PC), read by the C# parser. If either side changes a name, a label or a number format, this fails (issue #177).
/// To refresh: run the host with `-console -config <conf>` (conf as in snowflake\host\testdata\midway-written-testrun.conf with
/// Enabled=1, Capacity=2, CapGB=1, CapDay=5), fetch /metrics, keep the midway_snowflake_ and tor_snowflake_proxy lines.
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
    [InlineData("midway_snowflake_settings{sha256=\"ABC\"} 1")]                                                                   // not 64 lowercase hex digits
    [InlineData("midway_snowflake_settings{sha256=\"0483c6899acc30ff3323106f83840b93cde5c7cad4142ab2ca773eb297b53834\"} 0")]   // not the current one
    [InlineData("midway_snowflake_settings 1")]                                                                                   // no fingerprint
    public void AFingerprintThatIsNotOneIsIgnored(string line)
    {
        Assert.Equal(string.Empty, SnowflakeMetrics.Parse("midway_snowflake_state{state=\"running\"} 1\n" + line + "\n").SettingsSha256);
    }

    [Fact]
    public void ASwitchedOffHostsRealPageIsRead()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(Page("off"));
        Assert.Equal(ProxyState.Off, r.State);
        Assert.Equal(0, r.ClientsNow);
    }

    [Theory]
    [InlineData("running", "Starting up.")]
    [InlineData("off", "The proxy is switched off.")]
    [InlineData("nat-open", "Ready: waiting for someone to connect.")]
    [InlineData("nat-moderate", "Ready, but this network suits fewer kinds of visitor.")]
    [InlineData("nat-strict", "Ready, but this network suits fewer kinds of visitor.")]
    public void TheRealPagesGiveTheSentencesThePersonSees(string page, string headline)
    {
        Assert.Equal(headline, SnowflakeSummary.Of(SnowflakeMetrics.Parse(Page(page))).Headline);
    }

    // The three pages are what the host's own listener and metrics page write when the proxy library reports each NAT type it can
    // (proxy/lib/snowflake.go v2.15.4 lines 1001, 1017, 1021): the host passes the library's word through, and the C# must understand it.
    // The old tests used made-up "restricted" and "unrestricted", which the library no longer says, so the warning never showed (#181, item 1).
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
        Assert.Contains($"midway_snowflake_nat_type{{type=\"{nat}\"}} 1", Page(page), StringComparison.Ordinal);   // the page really says it
    }

    [Fact]
    public void EveryMidwaySeriesTheParserReadsIsOnTheRealPage()
    {
        string page = Page("running");
        foreach (string series in new[]
        {
            "midway_snowflake_info", "midway_snowflake_clients", "midway_snowflake_nat_type", "midway_snowflake_broker_ok",
            "midway_snowflake_bridge_ok", "midway_snowflake_state", "midway_snowflake_month_kb", "midway_snowflake_day_kb",
            "midway_snowflake_day_connections", "midway_snowflake_month_connections", "midway_snowflake_period_start_seconds",
            "midway_snowflake_cap_kb", "midway_snowflake_proxy_starts",
        })
        {
            Assert.Contains(series, page, StringComparison.Ordinal);
        }
    }
}