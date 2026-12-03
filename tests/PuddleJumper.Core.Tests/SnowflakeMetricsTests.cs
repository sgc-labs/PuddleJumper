// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PuddleJumper.Core.Tests;

/// <summary>The Snowflake host's metrics page as a reading, and the sentence each state gets (issue #169).</summary>
public sealed class SnowflakeMetricsTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public SnowflakeMetricsTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    private const string Page = """
        # HELP tor_snowflake_proxy_connections_total upstream's counter
        tor_snowflake_proxy_connections_total{country="au"} 4
        # HELP midway_snowflake_info Midway's Snowflake host
        # TYPE midway_snowflake_info gauge
        midway_snowflake_info{commit="abc",upstream="v2.11.0",version="0.9.0"} 1
        midway_snowflake_clients 3
        midway_snowflake_nat_type{type="open"} 1
        midway_snowflake_broker_ok 1
        midway_snowflake_broker_last_ok_seconds 1796000000
        midway_snowflake_bridge_ok 1
        midway_snowflake_bridge_retry_at_seconds 0
        midway_snowflake_state{state="running"} 1
        midway_snowflake_month_kb{dir="in"} 1200
        midway_snowflake_month_kb{dir="out"} 3400
        midway_snowflake_day_kb{dir="in"} 100
        midway_snowflake_day_kb{dir="out"} 250
        midway_snowflake_day_connections 5
        midway_snowflake_month_connections 41
        midway_snowflake_period_start_seconds 1795000000
        midway_snowflake_cap_kb 100000000
        midway_snowflake_proxy_starts 2
        midway_snowflake_settings{sha256="00ff"} 1
        """;

    private static string With(string state, params string[] replace)
    {
        string page = Page.Replace("{state=\"running\"}", "{state=\"" + state + "\"}", StringComparison.Ordinal);
        for (int i = 0; i + 1 < replace.Length; i += 2) { page = page.Replace(replace[i], replace[i + 1], StringComparison.Ordinal); }
        return page;
    }

    [Fact]
    public void AFullPageIsRead()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(Page);
        Assert.Equal(ProxyState.Running, r.State);
        Assert.Equal(3, r.ClientsNow);
        Assert.Equal("open", r.NatType);
        Assert.Equal(NetworkReach.EveryKind, r.Reach);
        Assert.True(r.BrokerOk);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1796000000), r.BrokerLastOk);
        Assert.True(r.BridgeOk);
        Assert.Null(r.BridgeRetryAt);
        Assert.Equal(350, r.DayKB);
        Assert.Equal(4600, r.PeriodKB);
        Assert.Equal(5, r.DayConnections);
        Assert.Equal(41, r.PeriodConnections);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1795000000), r.PeriodStart);
        Assert.Equal(100000000, r.CapKB);
        Assert.Equal(2, r.Starts);
        Assert.Equal("0.9.0", r.Version);
    }

    [Theory]
    [InlineData("starting", ProxyState.Starting)]
    [InlineData("running", ProxyState.Running)]
    [InlineData("paused_user", ProxyState.PausedByUser)]
    [InlineData("paused_battery", ProxyState.PausedOnBattery)]
    [InlineData("paused_cap", ProxyState.PausedByCap)]
    [InlineData("off", ProxyState.Off)]
    [InlineData("error", ProxyState.Error)]
    [InlineData("something_new", ProxyState.Unknown)]
    public void EveryStateTheHostHasIsKnown(string name, ProxyState expected)
    {
        Assert.Equal(expected, SnowflakeMetrics.Parse(With(name)).State);
    }

    [Fact]
    public void BeforeTheFirstPollTheFlagsAreNullNotFalse()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(With("starting", "midway_snowflake_broker_ok 1", "midway_snowflake_broker_ok -1", "midway_snowflake_bridge_ok 1", "midway_snowflake_bridge_ok -1"));
        Assert.Null(r.BrokerOk);
        Assert.Null(r.BridgeOk);
        Assert.False(SnowflakeMetrics.Parse(With("running", "midway_snowflake_broker_ok 1", "midway_snowflake_broker_ok 0")).BrokerOk);
    }

    [Fact]
    public void AMissingSeriesIsZeroOrNullNeverAnError()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse("midway_snowflake_state{state=\"off\"} 1\n");
        Assert.Equal(ProxyState.Off, r.State);
        Assert.Equal(0, r.ClientsNow);
        Assert.Equal("unknown", r.NatType);
        Assert.Null(r.BrokerOk);
        Assert.Null(r.PeriodStart);
        Assert.Equal(0, r.DayKB);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tor_relay_traffic_bytes_total 5\n")]
    [InlineData("midway_snowflake_clients 3\n")]
    [InlineData("<html>not a metrics page</html>")]
    public void APageThatIsNotTheHostsIsRefused(string? page)
    {
        Assert.False(SnowflakeMetrics.TryParse(page, out SnowflakeReading? r));
        Assert.Null(r);
        Assert.Equal(SnowflakeMetrics.NotHostMessage, Assert.Throws<FormatException>(() => SnowflakeMetrics.Parse(page)).Message);
    }

    [Fact]
    public void LinesThatAreBrokenAreSkippedAndTheRestIsStillRead()
    {
        string page = "midway_snowflake_clients NaN\nmidway_snowflake_day_connections {\nmidway_snowflake_month_connections 7\nmidway_snowflake_state{state=\"running\" 1\nmidway_snowflake_state{state=\"error\"} 1\n";
        SnowflakeReading r = SnowflakeMetrics.Parse(page);
        Assert.Equal(ProxyState.Error, r.State);
        Assert.Equal(0, r.ClientsNow);
        Assert.Equal(7, r.PeriodConnections);
    }

    [Fact]
    public void NegativeAndHugeNumbersAreKeptInRange()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(With("running", "midway_snowflake_clients 3", "midway_snowflake_clients -5", "midway_snowflake_period_start_seconds 1795000000", "midway_snowflake_period_start_seconds 1e30"));
        Assert.Equal(0, r.ClientsNow);
        Assert.Null(r.PeriodStart);
    }

    [Fact]
    public void ALabelWithEscapesAndAnInfinityDoNotBreakIt()
    {
        string page = "midway_snowflake_info{version=\"a\\\"b\\\\c\",upstream=\"x\"} 1\nmidway_snowflake_clients +Inf\nmidway_snowflake_state{state=\"running\"} 1\n";
        SnowflakeReading r = SnowflakeMetrics.Parse(page);
        Assert.Equal("a\"b\\c", r.Version);
        Assert.Equal(0, r.ClientsNow);
    }

    [Fact]
    public void ATimestampAfterTheValueIsIgnored()
    {
        Assert.Equal(3, SnowflakeMetrics.Parse("midway_snowflake_state{state=\"running\"} 1 1796000000000\nmidway_snowflake_clients 3 1796000000000\n").ClientsNow);
    }

    private static SnowflakeSummary Summary(string state, params string[] replace) => SnowflakeSummary.Of(SnowflakeMetrics.Parse(With(state, replace)));

    [Fact]
    public void NoAnswerIsAProblemWithANextStep()
    {
        SnowflakeSummary s = SnowflakeSummary.Of(null);
        Assert.Equal(SummaryLevel.Problem, s.Level);
        Assert.Equal("Puddle Jumper is not sharing.", s.Headline);
        Assert.Equal("Press Start sharing to turn it on.", s.NextStep);
        Assert.DoesNotContain("service", s.NextStep, StringComparison.OrdinalIgnoreCase);   // a beginner is never told to start a Windows service
    }

    [Fact]
    public void AProxyThatDidNotStayOnAndOneThatIsNotSetUpHaveTheirOwnSentences()
    {
        Assert.Equal("Puddle Jumper did not stay on.", SnowflakeSummary.NotStaying.Headline);
        Assert.Equal("Press Start sharing to try again.", SnowflakeSummary.NotStaying.NextStep);
        Assert.Equal("Puddle Jumper is not set up on this PC yet.", SnowflakeSummary.NotSetUp.Headline);
        Assert.Equal("Press Set up. Windows will ask for your permission first.", SnowflakeSummary.NotSetUp.NextStep);   // the button that is there
    }

    [Fact]
    public void StartingUpIsNotAProblem()
    {
        Assert.Equal(SummaryLevel.Paused, SnowflakeSummary.StartingUp.Level);
        Assert.Equal("Puddle Jumper is starting up.", SnowflakeSummary.StartingUp.Headline);
    }

    [Fact]
    public void RunningWithPeopleSaysHowMany()
    {
        Assert.Equal(new SnowflakeSummary(SummaryLevel.Good, "Puddle Jumper is helping 3 people right now.", string.Empty), Summary("running"));
        Assert.Equal("Puddle Jumper is helping 1 person right now.", Summary("running", "midway_snowflake_clients 3", "midway_snowflake_clients 1").Headline);
    }

    [Fact]
    public void RunningWithNoOneIsReady()
    {
        Assert.Equal(new SnowflakeSummary(SummaryLevel.Good, "Puddle Jumper is ready and waiting for someone to connect.", string.Empty), Summary("running", "midway_snowflake_clients 3", "midway_snowflake_clients 0"));
    }

    // The proxy library (v2.15.4) says open, moderate or strict (proxy/lib/snowflake.go:1001, 1017, 1021); its older words are read too.
    [Theory]
    [InlineData("moderate")]
    [InlineData("strict")]
    [InlineData("restricted")]
    public void ANetworkThatSuitsFewerVisitorsIsAWarningNotAProblem(string type)
    {
        SnowflakeSummary s = Summary("running", "midway_snowflake_clients 3", "midway_snowflake_clients 0", "type=\"open\"", $"type=\"{type}\"");
        Assert.Equal(SummaryLevel.Warning, s.Level);
        Assert.Equal("Puddle Jumper is ready, but this network suits fewer kinds of visitor.", s.Headline);
        Assert.Equal("Some home routers do this. You can still help people, just not everyone.", s.NextStep);
    }

    [Theory]
    [InlineData("open", NetworkReach.EveryKind)]
    [InlineData("unrestricted", NetworkReach.EveryKind)]
    [InlineData("moderate", NetworkReach.FewerKinds)]
    [InlineData("strict", NetworkReach.FewerKinds)]
    [InlineData("restricted", NetworkReach.FewerKinds)]
    [InlineData("unknown", NetworkReach.NotKnown)]
    [InlineData("", NetworkReach.NotKnown)]
    [InlineData("something new", NetworkReach.NotKnown)]
    [InlineData("OPEN", NetworkReach.NotKnown)]   // the library writes lower case; anything else is not a name this version knows
    public void EveryNameTheLibraryHasHasAMeaning(string type, NetworkReach reach)
    {
        Assert.Equal(reach, new SnowflakeReading { NatType = type }.Reach);
    }

    [Theory]
    [InlineData("open", SummaryLevel.Good, "Puddle Jumper is ready and waiting for someone to connect.")]
    [InlineData("unrestricted", SummaryLevel.Good, "Puddle Jumper is ready and waiting for someone to connect.")]
    [InlineData("unknown", SummaryLevel.Good, "Puddle Jumper is ready and waiting for someone to connect.")]   // not found out yet is no reason to warn
    public void AnOpenOrUnknownNetworkIsNotWarnedAbout(string type, SummaryLevel level, string headline)
    {
        SnowflakeSummary s = Summary("running", "midway_snowflake_clients 3", "midway_snowflake_clients 0", "type=\"open\"", $"type=\"{type}\"");
        Assert.Equal((level, headline), (s.Level, s.Headline));
    }

    [Fact]
    public void AFailedBrokerPollComesBeforeEverythingElse()
    {
        SnowflakeSummary s = Summary("running", "midway_snowflake_clients 3", "midway_snowflake_clients 0", "midway_snowflake_broker_ok 1", "midway_snowflake_broker_ok 0", "midway_snowflake_bridge_ok 1", "midway_snowflake_bridge_ok 0");
        Assert.Equal(SummaryLevel.Warning, s.Level);   // the Tor Project may have answered with an error: nothing to blame this PC for
        Assert.Equal("The Tor Project did not give Puddle Jumper any work just now.", s.Headline);
        Assert.Contains("usually clears by itself", s.NextStep, StringComparison.Ordinal);
        Assert.EndsWith("If it does not clear within an hour, check this PC's internet connection.", s.NextStep, StringComparison.Ordinal);   // the one thing the person can check
    }

    [Fact]
    public void AServerThatDidNotAnswerAlsoSaysWhatToCheckIfItDoesNotClear()
    {
        SnowflakeSummary s = Summary("running", "midway_snowflake_clients 3", "midway_snowflake_clients 0", "midway_snowflake_bridge_ok 1", "midway_snowflake_bridge_ok 0");
        Assert.Contains("This usually clears by itself.", s.NextStep, StringComparison.Ordinal);
        Assert.EndsWith("check this PC's internet connection.", s.NextStep, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedBridgeCheckSaysWhenItIsTriedAgain()
    {
        long at = DateTimeOffset.Now.ToUnixTimeSeconds() + 600;
        SnowflakeSummary s = Summary("running", "midway_snowflake_clients 3", "midway_snowflake_clients 0", "midway_snowflake_bridge_ok 1", "midway_snowflake_bridge_ok 0", "midway_snowflake_bridge_retry_at_seconds 0", "midway_snowflake_bridge_retry_at_seconds " + at.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(SummaryLevel.Warning, s.Level);
        Assert.Contains("did not answer", s.Headline, StringComparison.Ordinal);
        Assert.Contains("It tries again at about " + DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime().ToString("t", CultureInfo.CurrentCulture), s.NextStep, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-600)]            // a time already gone is the host's estimate that has passed
    [InlineData(13 * 3600)]       // a wait of hours is not worth a clock time
    public void ARetryTimeThatIsPastOrFarOffIsNotSaid(int secondsFromNow)
    {
        long at = DateTimeOffset.Now.ToUnixTimeSeconds() + secondsFromNow;
        SnowflakeSummary s = Summary("running", "midway_snowflake_clients 3", "midway_snowflake_clients 0", "midway_snowflake_bridge_ok 1", "midway_snowflake_bridge_ok 0", "midway_snowflake_bridge_retry_at_seconds 0", "midway_snowflake_bridge_retry_at_seconds " + at.ToString(CultureInfo.InvariantCulture));
        Assert.DoesNotContain("tries again at", s.NextStep, StringComparison.Ordinal);
    }

    [Fact]
    public void PeopleStillConnectedAreSaidEvenWhenNewOnesCannotBeSentToYou()
    {
        SnowflakeSummary s = Summary("running", "midway_snowflake_broker_ok 1", "midway_snowflake_broker_ok 0");
        Assert.Equal(SummaryLevel.Warning, s.Level);
        Assert.Equal("Puddle Jumper is helping 3 people right now.", s.Headline);
        Assert.Contains("New people cannot be sent to you", s.NextStep, StringComparison.Ordinal);
        Assert.Equal(SummaryLevel.Warning, Summary("running", "midway_snowflake_bridge_ok 1", "midway_snowflake_bridge_ok 0").Level);
    }

    [Fact]
    public void NoSentenceNamesAWindowsServiceOrTorJargon()
    {
        foreach (string state in new[] { "starting", "running", "paused_user", "paused_battery", "paused_cap", "off", "error", "x" })
        {
            foreach (string replace in new[] { string.Empty, "midway_snowflake_broker_ok 1|midway_snowflake_broker_ok 0", "midway_snowflake_bridge_ok 1|midway_snowflake_bridge_ok 0", "type=\"open\"|type=\"strict\"" })
            {
                SnowflakeSummary s = replace.Length == 0 ? Summary(state) : Summary(state, replace.Split('|'));
                string all = s.Headline + " " + s.NextStep;
                Assert.DoesNotContain("service", all, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("broker", all, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("bridge", all, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("NAT", all, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData("starting", SummaryLevel.Paused, "Puddle Jumper is starting up.")]
    [InlineData("paused_user", SummaryLevel.Paused, "Puddle Jumper is paused.")]   // its next step is checked on its own below
    [InlineData("paused_battery", SummaryLevel.Paused, "Puddle Jumper is paused while this PC is on battery.")]
    [InlineData("paused_cap", SummaryLevel.Paused, "Puddle Jumper is paused: the data limit for this period is used.")]
    [InlineData("off", SummaryLevel.Paused, "Puddle Jumper is switched off.")]
    [InlineData("error", SummaryLevel.Problem, "Puddle Jumper ran into an error.")]
    [InlineData("something_new", SummaryLevel.Problem, "Puddle Jumper is in a state this version does not know.")]
    public void EveryOtherStateHasItsSentence(string state, SummaryLevel level, string headline)
    {
        SnowflakeSummary s = Summary(state);
        Assert.Equal(level, s.Level);
        Assert.Equal(headline, s.Headline);
        Assert.NotEmpty(s.NextStep);
    }

    [Fact]
    public void TotalsGiveTodayAndThisPeriodInPlainUnits()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(Page);
        string since = DateTimeOffset.FromUnixTimeSeconds(1795000000).ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
        // two sentences each: the traffic is everything passed on in the period, open connections included, so it is not said as the finished ones' traffic
        Assert.Equal("Today: 5 connections finished. 350 KB passed through." + Environment.NewLine + "Since " + since + ": 41 connections finished. 4.6 MB passed through.", SnowflakeSummary.Totals(r));
        Assert.StartsWith("Today: 1 connection finished. ", SnowflakeSummary.Totals(r with { DayConnections = 1 }), StringComparison.Ordinal);
        Assert.Contains("This period: 41 connections finished.", SnowflakeSummary.Totals(r with { PeriodStart = null }), StringComparison.Ordinal);
        Assert.Contains("This period:", SnowflakeSummary.Totals(r with { PeriodStart = DateTimeOffset.Now.AddDays(30) }), StringComparison.Ordinal);   // a clock that was ahead
        Assert.DoesNotContain("finished,", SnowflakeSummary.Totals(r), StringComparison.Ordinal);   // never "N finished, X": that reads as their traffic
    }

    [Fact]
    public void APauseSaysWhatItCameToAndWhenItEnds()
    {
        SnowflakeSummary s = Summary("paused_user");
        Assert.Equal(SummaryLevel.Paused, s.Level);
        Assert.Equal("Choose Continue sharing to help people again; it can take a few minutes to start. Anyone who was using it was disconnected. If Windows restarts, it helps again by itself.", s.NextStep);
    }

    [Fact]
    public void ASwitchedOffProxyHasAButtonAndSaysSo()
    {
        SnowflakeSummary s = Summary("off");
        Assert.Equal("Press Switch sharing on to turn it on again. Windows asks for your permission first.", s.NextStep);
        Assert.Equal(ControlAction.SwitchOn, SnowflakeServiceControl.ActionFor(SnowflakeMetrics.Parse(With("off"))));   // the sentence names a button that is offered
        Assert.NotEqual(ControlAction.SwitchOn, SnowflakeServiceControl.ActionFor(SnowflakeMetrics.Parse(With("running"))));
    }

    [Fact]
    public void AnErrorSaysWhereToGoWhenItKeepsHappening()
    {
        SnowflakeSummary s = Summary("error");
        Assert.Equal("It tries again every 5 minutes by itself. If this keeps happening, open About and press Save a support report, then send the file to whoever is helping you.", s.NextStep);
        Assert.DoesNotContain("please report", s.NextStep, StringComparison.OrdinalIgnoreCase);
    }
}
