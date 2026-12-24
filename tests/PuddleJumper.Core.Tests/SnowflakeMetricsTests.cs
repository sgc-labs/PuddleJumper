// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PuddleJumper.Core.Tests;

/// <summary>The Snowflake host's metrics page as a reading, and the sentence each state gets.</summary>
public sealed class SnowflakeMetricsTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public SnowflakeMetricsTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    private const string Page = """
        # HELP tor_snowflake_proxy_connections_total upstream's counter
        tor_snowflake_proxy_connections_total{country="au"} 4
        # HELP sgc_snowflake_info SGC Labs' Snowflake host
        # TYPE sgc_snowflake_info gauge
        sgc_snowflake_info{commit="abc",upstream="v2.11.0",version="0.9.0"} 1
        sgc_snowflake_clients 3
        sgc_snowflake_nat_type{type="open"} 1
        sgc_snowflake_broker_ok 1
        sgc_snowflake_broker_last_ok_seconds 1796000000
        sgc_snowflake_bridge_ok 1
        sgc_snowflake_bridge_retry_at_seconds 0
        sgc_snowflake_state{state="running"} 1
        sgc_snowflake_month_kb{dir="in"} 1200
        sgc_snowflake_month_kb{dir="out"} 3400
        sgc_snowflake_day_kb{dir="in"} 100
        sgc_snowflake_day_kb{dir="out"} 250
        sgc_snowflake_day_connections 5
        sgc_snowflake_month_connections 41
        sgc_snowflake_period_start_seconds 1795000000
        sgc_snowflake_cap_kb 100000000
        sgc_snowflake_proxy_starts 2
        sgc_snowflake_settings{sha256="00ff"} 1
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
        Assert.Null(r.RateMbit);   // a program that knows no speed limit does not say one
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("20", 20)]
    [InlineData("10000", 10000)]
    [InlineData("10001", null)]
    [InlineData("-1", null)]
    [InlineData("1.5", null)]
    public void TheSpeedLimitInForceIsReadAsAWholeNumber(string said, int? mbit) =>
        Assert.Equal(mbit, SnowflakeMetrics.Parse("sgc_snowflake_state{state=\"running\"} 1\nsgc_snowflake_rate_limit_mbit " + said + "\n").RateMbit);

    [Theory]
    [InlineData("starting", ProxyState.Starting)]
    [InlineData("running", ProxyState.Running)]
    [InlineData("paused_user", ProxyState.PausedByUser)]
    [InlineData("paused_battery", ProxyState.PausedOnBattery)]
    [InlineData("paused_metered", ProxyState.PausedOnMetered)]
    [InlineData("paused_cap", ProxyState.PausedByCap)]
    [InlineData("paused_totals", ProxyState.PausedForLostTotals)]
    [InlineData("paused_unsaved", ProxyState.PausedUntilSaved)]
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
        SnowflakeReading r = SnowflakeMetrics.Parse(With("starting", "sgc_snowflake_broker_ok 1", "sgc_snowflake_broker_ok -1", "sgc_snowflake_bridge_ok 1", "sgc_snowflake_bridge_ok -1"));
        Assert.Null(r.BrokerOk);
        Assert.Null(r.BridgeOk);
        Assert.False(SnowflakeMetrics.Parse(With("running", "sgc_snowflake_broker_ok 1", "sgc_snowflake_broker_ok 0")).BrokerOk);
    }

    [Fact]
    public void AMissingSeriesIsZeroOrNullNeverAnError()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse("sgc_snowflake_state{state=\"off\"} 1\n");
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
    [InlineData("sgc_snowflake_clients 3\n")]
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
        string page = "sgc_snowflake_clients NaN\nsgc_snowflake_day_connections {\nsgc_snowflake_month_connections 7\nsgc_snowflake_state{state=\"running\" 1\nsgc_snowflake_state{state=\"error\"} 1\n";
        SnowflakeReading r = SnowflakeMetrics.Parse(page);
        Assert.Equal(ProxyState.Error, r.State);
        Assert.Equal(0, r.ClientsNow);
        Assert.Equal(7, r.PeriodConnections);
    }

    [Fact]
    public void NegativeAndHugeNumbersAreKeptInRange()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(With("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients -5", "sgc_snowflake_period_start_seconds 1795000000", "sgc_snowflake_period_start_seconds 1e30"));
        Assert.Equal(0, r.ClientsNow);
        Assert.Null(r.PeriodStart);
    }

    [Fact]
    public void ALabelWithEscapesAndAnInfinityDoNotBreakIt()
    {
        string page = "sgc_snowflake_info{version=\"a\\\"b\\\\c\",upstream=\"x\"} 1\nsgc_snowflake_clients +Inf\nsgc_snowflake_state{state=\"running\"} 1\n";
        SnowflakeReading r = SnowflakeMetrics.Parse(page);
        Assert.Equal("a\"b\\c", r.Version);
        Assert.Equal(0, r.ClientsNow);
    }

    [Fact]
    public void ATimestampAfterTheValueIsIgnored()
    {
        Assert.Equal(3, SnowflakeMetrics.Parse("sgc_snowflake_state{state=\"running\"} 1 1796000000000\nsgc_snowflake_clients 3 1796000000000\n").ClientsNow);
    }

    private static SnowflakeSummary Summary(string state, params string[] replace) => SnowflakeSummary.Of(SnowflakeMetrics.Parse(With(state, replace)));
    [Fact]
    public void NoAnswerIsAProblemWithANextStep()
    {
        SnowflakeSummary s = SnowflakeSummary.Of(null);
        Assert.Equal(SummaryLevel.Problem, s.Level);
        Assert.Equal("Not running", s.Headline);
        Assert.Equal("Press Start sharing.", s.Line);
        Assert.DoesNotContain("service", s.Line + s.More, StringComparison.OrdinalIgnoreCase);   // a beginner is never told to start a Windows service
    }

    [Fact]
    public void NotStayingAndReadyToStartHaveTheirOwnWords()
    {
        Assert.Equal("Did not stay on", SnowflakeSummary.NotStaying.Headline);
        Assert.Equal("Press Start sharing to try again.", SnowflakeSummary.NotStaying.Line);
        Assert.Equal("Ready to start", SnowflakeSummary.ReadyToStart.Headline);
        Assert.Equal("People whose internet is censored will connect through this PC. They can see its internet address.", SnowflakeSummary.ReadyToStart.Line);
        Assert.Contains("Sharing carries on after a restart.", SnowflakeSummary.ReadyToStart.More, StringComparison.Ordinal);   // it carries on after a restart: said before the first start
    }

    [Fact]
    public void StartingUpAndCheckingAreNotProblems()
    {
        Assert.Equal(SummaryLevel.Paused, SnowflakeSummary.StartingUp.Level);
        Assert.Equal("Starting up", SnowflakeSummary.StartingUp.Headline);
        Assert.Equal(SummaryLevel.Paused, SnowflakeSummary.Looking.Level);   // before the first reading it is looking: it does not say it is not running
        Assert.Equal("Checking…", SnowflakeSummary.Looking.Headline);
        Assert.True(SnowflakeSummary.Looking.IsLooking);
        Assert.False(SnowflakeSummary.StartingUp.IsLooking);
        Assert.Equal(string.Empty, SnowflakeSummary.Looking.More);   // it lasts seconds: nothing to open, and no advice that would not be true ("close it and open it again" only hides it to the tray)
    }

    [Fact]
    public void RunningWithPeopleSaysHowMany()
    {
        SnowflakeSummary s = Summary("running");
        Assert.Equal((SummaryLevel.Good, "Helping 3 people now", SnowflakeSummary.HelpingLine), (s.Level, s.Headline, s.Line));
        Assert.Equal("Helping 1 person now", Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 1").Headline);
    }

    [Fact]
    public void RunningWithNoOneIsReady()
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0");
        Assert.Equal((SummaryLevel.Good, "Sharing", "Waiting for someone to connect."), (s.Level, s.Headline, s.Line));
    }

    private const string StricterRouter = "Most home routers do this. You can still help some people, and nothing needs changing.";

    // A stricter router is a limit, not a fault: a calm note in the good state, never amber, and there whether or not someone is connected
    // (it used to be said only while nobody was, so it vanished when the first person connected).
    [Theory]
    [InlineData("moderate", 0)]
    [InlineData("strict", 0)]
    [InlineData("restricted", 0)]
    [InlineData("moderate", 3)]
    [InlineData("strict", 3)]
    [InlineData("restricted", 3)]
    public void ALimitingNetworkIsACalmNoteNotAWarning(string type, int people)
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients " + people.ToString(CultureInfo.InvariantCulture), "type=\"open\"", $"type=\"{type}\"");
        Assert.Equal(SummaryLevel.Good, s.Level);
        Assert.Equal(people == 0 ? "Sharing" : "Helping 3 people now", s.Headline);
        Assert.Equal("Your network limits who you can help.", s.Line);
        Assert.Equal(StricterRouter + "\r\n\r\n" + SnowflakeSummary.WorkingMore, s.More);
        Assert.InRange(s.Line.Split(' ').Length, 1, 8);
        foreach (string word in new[] { "visitor", "kinds", "warning", "fault.", "NAT" }) { Assert.DoesNotContain(word, s.Headline + " " + s.Line, StringComparison.OrdinalIgnoreCase); }
        Assert.Contains("nothing needs changing.", s.More, StringComparison.Ordinal);   // what is limited, and that there is nothing to do
    }

    // the VPN advice of the README must reach a person who never reads it: under Learn more while sharing works (ready, helping, whatever the network says).
    [Theory]
    [InlineData("open", 0)]
    [InlineData("moderate", 0)]
    [InlineData("unknown", 0)]
    [InlineData("open", 3)]
    [InlineData("strict", 3)]
    public void ReadyOrHelpingPutsVpnAdviceOnlyInLearnMore(string type, int people)
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients " + people.ToString(CultureInfo.InvariantCulture), "type=\"open\"", $"type=\"{type}\"");
        Assert.Equal(SummaryLevel.Good, s.Level);
        Assert.EndsWith(SnowflakeSummary.WorkingMore, s.More, StringComparison.Ordinal);   // the VPN advice, then what Resource Monitor shows
        Assert.DoesNotContain("VPN", s.Headline + " " + s.Line, StringComparison.Ordinal);   // it is a thing to open Learn more for, not on show (the word budget)
    }

    // what a person sees in Resource Monitor or a firewall's log is said in the same two states as the VPN advice, after it, and nowhere a person is told of a fault.
    [Fact]
    public void ResourceMonitorIsExplainedOnlyWhileSharing()
    {
        SnowflakeReading running = new() { State = ProxyState.Running, BrokerOk = true, BridgeOk = true };
        foreach (NetworkReach reach in Enum.GetValues<NetworkReach>())
        {
            Assert.EndsWith("\r\n\r\n" + SnowflakeSummary.AddressesMore, SnowflakeSummary.Of(running with { NatType = reach == NetworkReach.EveryKind ? "open" : reach == NetworkReach.FewerKinds ? "strict" : "unknown" }).More, StringComparison.Ordinal);
        }
        Assert.EndsWith("\r\n\r\n" + SnowflakeSummary.AddressesMore, SnowflakeSummary.Of(running with { ClientsNow = 2 }).More, StringComparison.Ordinal);
        foreach (SnowflakeSummary s in new[]
        {
            SnowflakeSummary.Of(running with { BrokerOk = false }), SnowflakeSummary.Of(running with { BridgeOk = false }), SnowflakeSummary.Of(running with { BrokerOk = false, ClientsNow = 2 }),
            SnowflakeSummary.Of(running with { State = ProxyState.PausedByUser }), SnowflakeSummary.Of(running with { State = ProxyState.Error }), SnowflakeSummary.Of(null), SnowflakeSummary.StartingUp,
        })
        {
            Assert.DoesNotContain("Resource Monitor", s.More, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("Resource Monitor", SnowflakeSummary.Of(running).Headline + SnowflakeSummary.Of(running).Line, StringComparison.Ordinal);   // not on show: the word budget
    }

    [Fact]
    public void TheVpnAdviceClaimsNoMoreThanTheReadme()
    {
        string vpn = SnowflakeSummary.VpnMore;
        Assert.StartsWith("Stop sharing while a VPN is connected. Press Start sharing afterwards.", vpn, StringComparison.Ordinal);   // the README's advice, and the two buttons the window has
        Assert.DoesNotContain("reach a VPN", vpn, StringComparison.Ordinal);
        Assert.DoesNotContain("guess", vpn, StringComparison.OrdinalIgnoreCase);   // no reason of our own in the window
        foreach (string claim in new[] { "detect", "found", "blocked", "turn off", "turn the VPN off", "service", "relay" })
        {
            Assert.DoesNotContain(claim, vpn, StringComparison.OrdinalIgnoreCase);   // the app does not look for a VPN, and a beginner is told no jargon
        }
        Assert.InRange(vpn.Split(' ').Length, 10, 25);   // kept short: it is behind Learn more
    }

    // The advice is for the states where sharing works. A warning's Learn more is about the server that did not answer (nothing in the code ties that to a VPN), a pause's and a
    // problem's are about their own states: none of them says a thing the app does not know.
    [Fact]
    public void TheVpnAdviceIsOnlyInTheStatesWhereSharingWorks()
    {
        SnowflakeReading running = new() { State = ProxyState.Running, BrokerOk = true, BridgeOk = true };
        foreach (SnowflakeSummary s in new[]
        {
            SnowflakeSummary.Of(running with { BrokerOk = false }), SnowflakeSummary.Of(running with { BridgeOk = false }), SnowflakeSummary.Of(running with { BrokerOk = false, ClientsNow = 2 }),
            SnowflakeSummary.Of(running with { State = ProxyState.PausedByUser }), SnowflakeSummary.Of(running with { State = ProxyState.Error }), SnowflakeSummary.Of(null), SnowflakeSummary.StartingUp,
        })
        {
            Assert.DoesNotContain("VPN", s.More, StringComparison.Ordinal);
        }
        Assert.Contains(SnowflakeSummary.VpnMore, SnowflakeSummary.Of(running).More, StringComparison.Ordinal);
        Assert.Contains(SnowflakeSummary.VpnMore, SnowflakeSummary.Of(running with { ClientsNow = 2 }).More, StringComparison.Ordinal);
    }

    [Fact]
    public void OpenAndUntestedNetworksHaveNothingToSay()
    {
        Assert.Equal(SnowflakeSummary.WorkingMore, Summary("running", "type=\"open\"", "type=\"open\"").More);
        Assert.Equal(SnowflakeSummary.WorkingMore, Summary("running", "type=\"open\"", "type=\"unknown\"").More);   // true before the first test and after one that failed
        foreach (string type in new[] { "open", "moderate", "strict", "unknown" })
        {
            string all = Summary("running", "type=\"open\"", $"type=\"{type}\"").More;
            Assert.DoesNotContain("visitor", all, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("kinds", all, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void NothingNeedsChangingIsNotSaidWhileAServerDoesNotAnswer()
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "type=\"open\"", "type=\"strict\"", "sgc_snowflake_broker_ok 1", "sgc_snowflake_broker_ok 0");
        Assert.Equal((SummaryLevel.Warning, "Server not answering"), (s.Level, s.Headline));   // the server is the warning
        Assert.DoesNotContain("nothing needs changing", s.More, StringComparison.Ordinal);      // the router's calm note would contradict it
    }

    [Fact]
    public void NorWhileHelpingWithTheBrokerFailing()
    {
        // the warning with people connected builds its Learn more on its own (no advice to check the connection)
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 2", "type=\"open\"", "type=\"moderate\"", "sgc_snowflake_broker_ok 1", "sgc_snowflake_broker_ok 0");
        Assert.Equal((SummaryLevel.Warning, "No new connections", "Helping 2 people now."), (s.Level, s.Headline, s.Line));
        Assert.DoesNotContain("nothing needs changing", s.More, StringComparison.Ordinal);
    }

    [Fact]
    public void NoLineSaysWhichProgramVersionIsRunning()
    {
        // "Proxy version 1" was the version of the sharing program's own metrics label: nothing a person can use, under the wrong name. Puddle Jumper's version is in About.
        // That line was built by the window (removed in 096c589), never by the summary, so this guards only the summary's own words; the window's guard is in PuddleJumperWindowTests.
        foreach (string state in new[] { "starting", "running", "paused_user", "off", "error" })
        {
            SnowflakeSummary s = Summary(state);
            Assert.DoesNotContain("version", s.Headline + " " + s.Line + " " + s.More, StringComparison.OrdinalIgnoreCase);
        }
    }

    // The proxy library (v2.15.5) says open, moderate or strict (proxy/lib/snowflake.go:1001, 1017, 1021); its older words are read too.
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
    [InlineData("open", SummaryLevel.Good, "Sharing")]
    [InlineData("unrestricted", SummaryLevel.Good, "Sharing")]
    [InlineData("unknown", SummaryLevel.Good, "Sharing")]   // not found out yet is no reason to warn
    public void AnOpenOrUnknownNetworkIsNotWarnedAbout(string type, SummaryLevel level, string headline)
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "type=\"open\"", $"type=\"{type}\"");
        Assert.Equal((level, headline), (s.Level, s.Headline));
    }

    // with outbound UDP blocked the window said "Sharing" while every person sent here failed to connect
    [Theory]
    [InlineData("open")]
    [InlineData("restricted")]
    public void SixUnreachedPeopleInARowAreAWarning(string type)
    {
        SnowflakeSummary Unopened(int n, int people = 0, string broker = "1") => Summary("running", "sgc_snowflake_clients 3",
            $"sgc_snowflake_clients {people}\nsgc_snowflake_unopened_in_a_row {n}", "type=\"open\"", $"type=\"{type}\"", "sgc_snowflake_broker_ok 1", $"sgc_snowflake_broker_ok {broker}");
        Assert.Equal(6, SnowflakeMetrics.Parse(With("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0\nsgc_snowflake_unopened_in_a_row 6")).UnopenedInARow);
        Assert.Equal(0, SnowflakeMetrics.Parse(With("running")).UnopenedInARow);   // a proxy from before it does not say: never a warning
        Assert.Equal((SummaryLevel.Good, "Sharing"), (Unopened(5).Level, Unopened(5).Headline));   // a stricter router alone sees a few fail
        SnowflakeSummary s = Unopened(6);
        Assert.Equal((SummaryLevel.Warning, "Connections are failing", "People cannot reach this PC just now."), (s.Level, s.Headline, s.Line));
        Assert.StartsWith("The last 6 people could not connect.", s.More, StringComparison.Ordinal);
        Assert.DoesNotContain("nothing needs changing", s.More, StringComparison.Ordinal);   // the stricter-router sentence would contradict the warning, even when the network tested strict
        Assert.EndsWith("A firewall, an antivirus, a VPN or the network may be blocking them.", s.More, StringComparison.Ordinal);
        Assert.Equal("Helping 1 person now", Unopened(6, people: 1).Headline);   // someone did reach it
        Assert.Equal("New people cannot connect just now.", Unopened(9, broker: "0").Line);   // a server that did not answer is said first
        Assert.InRange(SnowflakeSummary.UnreachableLine.Split(' ').Length, 1, 8);
    }

    [Fact]
    public void AFailedBrokerPollComesBeforeEverythingElse()
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "sgc_snowflake_broker_ok 1", "sgc_snowflake_broker_ok 0", "sgc_snowflake_bridge_ok 1", "sgc_snowflake_bridge_ok 0");
        Assert.Equal(SummaryLevel.Warning, s.Level);   // the Tor Project may have answered with an error: nothing to blame this PC for
        Assert.Equal("Server not answering", s.Headline);
        Assert.Equal("New people cannot connect just now.", s.Line);
        Assert.Contains("usually clears by itself", s.More, StringComparison.Ordinal);
        // a filtering name server gives this state with the internet working: what may be blocking the servers is named too
        Assert.EndsWith("If it lasts an hour, your network, internet provider, firewall or antivirus may be blocking it.", s.More, StringComparison.Ordinal);
    }

    [Fact]
    public void ABlockedServerNameIsSaidWhateverTheLastCheckGave()
    {
        const string Broker = "sgc_snowflake_broker_ok 1", Nobody = "sgc_snowflake_clients 0";
        foreach (string ok in new[] { "-1", "0", "1" })
        {
            string line = Broker[..^1] + ok + "\nsgc_snowflake_broker_name_blocked ";
            SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", Nobody, Broker, line + "1");
            Assert.Equal((SummaryLevel.Warning, "Sharing is blocked here", "New people cannot connect just now."), (s.Level, s.Headline, s.Line));
            Assert.Equal("The Tor Project's server is blocked for this PC. A web filter, an antivirus or your internet provider can do this.", s.More);
            Assert.Equal(NoticeAction.None, s.Fix);   // what blocks it is not known, so no button is offered
            SnowflakeSummary helping = Summary("running", Broker, line + "1");
            Assert.Equal((SummaryLevel.Warning, "No new connections", "Helping 3 people now.", s.More), (helping.Level, helping.Headline, helping.Line, helping.More));
            Assert.Null(helping.Fix);   // people are connected
            // 0 is not an all-clear, and an older program has no such line: both say what was said before
            foreach (string none in new[] { line + "0", line + "-1", Broker[..^1] + ok }) { Assert.Equal(Summary("running", "sgc_snowflake_clients 3", Nobody, Broker, Broker[..^1] + ok), Summary("running", "sgc_snowflake_clients 3", Nobody, Broker, none)); }
        }
        Assert.NotEqual("Sharing is blocked here", Summary("paused_user", Broker, Broker + "\nsgc_snowflake_broker_name_blocked 1").Headline);
    }

    [Fact]
    public void ANoAnswerWarningSaysWhatToCheckIfItLasts()
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "sgc_snowflake_bridge_ok 1", "sgc_snowflake_bridge_ok 0");
        Assert.Contains("This usually clears by itself.", s.More, StringComparison.Ordinal);
        Assert.EndsWith("your network, internet provider, firewall or antivirus may be blocking it.", s.More, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedBridgeCheckSaysWhenItIsTriedAgain()
    {
        long at = DateTimeOffset.Now.ToUnixTimeSeconds() + 600;
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "sgc_snowflake_bridge_ok 1", "sgc_snowflake_bridge_ok 0", "sgc_snowflake_bridge_retry_at_seconds 0", "sgc_snowflake_bridge_retry_at_seconds " + at.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(SummaryLevel.Warning, s.Level);
        Assert.StartsWith("A request to the Tor Project failed.", s.More, StringComparison.Ordinal);
        Assert.Contains("It tries again at about " + DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime().ToString("t", CultureInfo.CurrentCulture), s.More, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-600)]            // a time already gone is the host's estimate that has passed
    [InlineData(13 * 3600)]       // a wait of hours is not worth a clock time
    public void ARetryTimeThatIsPastOrFarOffIsNotSaid(int secondsFromNow)
    {
        long at = DateTimeOffset.Now.ToUnixTimeSeconds() + secondsFromNow;
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "sgc_snowflake_bridge_ok 1", "sgc_snowflake_bridge_ok 0", "sgc_snowflake_bridge_retry_at_seconds 0", "sgc_snowflake_bridge_retry_at_seconds " + at.ToString(CultureInfo.InvariantCulture));
        Assert.DoesNotContain("tries again at", s.More, StringComparison.Ordinal);
    }

    [Fact]
    public void PeopleStillConnectedAreSaidWhenNewOnesCannot()
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_broker_ok 1", "sgc_snowflake_broker_ok 0");
        Assert.Equal(SummaryLevel.Warning, s.Level);
        Assert.Equal("No new connections", s.Headline);
        Assert.Equal("Helping 3 people now.", s.Line);
        Assert.DoesNotContain("internet connection", s.More, StringComparison.Ordinal);   // people are connected, so this PC is online: no advice to check it
        Assert.Equal(SummaryLevel.Warning, Summary("running", "sgc_snowflake_bridge_ok 1", "sgc_snowflake_bridge_ok 0").Level);
    }

    [Fact]
    public void NoSentenceNamesAWindowsServiceOrTorJargon()
    {
        foreach (string state in new[] { "starting", "running", "paused_user", "paused_battery", "paused_metered", "paused_cap", "paused_totals", "paused_unsaved", "off", "error", "x" })
        {
            foreach (string replace in new[] { string.Empty, "sgc_snowflake_broker_ok 1|sgc_snowflake_broker_ok 0", "sgc_snowflake_bridge_ok 1|sgc_snowflake_bridge_ok 0", "type=\"open\"|type=\"strict\"" })
            {
                SnowflakeSummary s = replace.Length == 0 ? Summary(state) : Summary(state, replace.Split('|'));
                string all = s.Headline + " " + s.Line + " " + s.More;
                Assert.DoesNotContain("service", all, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("broker", all, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("bridge", all, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("NAT", all, StringComparison.Ordinal);
                Assert.DoesNotContain("proxy", all, StringComparison.OrdinalIgnoreCase);   // Puddle Jumper is the one thing that shares
            }
        }
    }

    private static readonly string[] s_longer = [EitherEnds, "It may still be on. Update Puddle Jumper to see.", SnowflakeSummary.AdministratorLine];

    private const string MeteredLine = "This is a limited-data connection.";

    [Fact]
    public void TheMeteredPauseGivesItsReasonUnderPaused()
    {
        SnowflakeSummary s = Summary("paused_metered");
        Assert.Equal("Paused", s.Headline);
        Assert.Equal(MeteredLine, s.Line);
        Assert.StartsWith("It continues on a connection that is not limited.", s.More, StringComparison.Ordinal);   // it goes on by itself: behind Learn more
    }

    [Fact]
    public void EveryHeadlineAndLineKeepToTheWordLimits()
    {
        List<SnowflakeSummary> all = [SnowflakeSummary.Of(null), SnowflakeSummary.Looking, SnowflakeSummary.StartingUp, SnowflakeSummary.NotStaying, SnowflakeSummary.SharingWithoutNumbers, SnowflakeSummary.ProgramMissing, SnowflakeSummary.ProgramAndCopyMissing,
            SnowflakeSummary.NeedsPuttingRight, SnowflakeSummary.SwitchedOff, SnowflakeSummary.Stopped(new StopFound(true)), SnowflakeSummary.Stopped(new StopFound(false)), SnowflakeSummary.ReadyToStart.NeedingAnAdministrator(),
            SnowflakeSummary.WithNumbers(SnowflakeSummary.SharingWithoutNumbers, new SharedNumbers(DateTimeOffset.UtcNow, 8, 350, new DateOnly(2026, 12, 1), 44, 4600) { ServersAnswered = false })];
        foreach (string state in new[] { "starting", "running", "paused_user", "paused_battery", "paused_metered", "paused_cap", "paused_totals", "paused_unsaved", "off", "error", "x" })
        {
            foreach (string replace in new[] { string.Empty, "sgc_snowflake_broker_ok 1|sgc_snowflake_broker_ok 0", "sgc_snowflake_bridge_ok 1|sgc_snowflake_bridge_ok 0", "type=\"open\"|type=\"strict\"", "sgc_snowflake_clients 3|sgc_snowflake_clients 0" })
            {
                all.Add(replace.Length == 0 ? Summary(state) : Summary(state, replace.Split('|')));
            }
        }
        // what a standard account is told where it gets no button
        all.AddRange([SnowflakeSummary.ProgramMissing.NeedingAnAdministrator(), Summary("off").NeedingAnAdministrator(), SnowflakeSummary.NotAnsweringYet.WithoutTheButtons(), SnowflakeSummary.Of(null).WithoutTheButtons(),
            SnowflakeSummary.NotStaying.WithoutTheButtons(), SnowflakeSummary.NotRunningYet.WithoutTheButtons(), SnowflakeSummary.StartingSoon.WithoutTheButtons(), Summary("paused_user").WithoutTheButtons(), SnowflakeSummary.ReadyToStart.WithoutTheButtons(), SnowflakeSummary.TotalsWereLost.WithoutTheButtons()]);
        foreach (SnowflakeSummary s in all)
        {
            Assert.InRange(s.Headline.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 1, 5);
            // the few agreed lines over eight say who has to do what, or when it goes on
            if (!s_longer.Contains(s.Line)) { Assert.InRange(s.Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 0, 8); }
            Assert.False(s.Headline.EndsWith('.'), s.Headline);   // a headline is not a sentence
        }
    }

    [Theory]
    [InlineData("starting", SummaryLevel.Paused, "Starting up")]
    [InlineData("paused_user", SummaryLevel.Paused, "Stopped")]   // its line is checked on its own below
    [InlineData("paused_battery", SummaryLevel.Paused, "Paused on battery")]
    [InlineData("paused_metered", SummaryLevel.Paused, "Paused")]
    [InlineData("paused_cap", SummaryLevel.Paused, "Data limit reached")]
    [InlineData("paused_unsaved", SummaryLevel.Warning, "Data count not saved")]
    [InlineData("paused_totals", SummaryLevel.Warning, "The data count was lost")]   // never that the limit is reached
    [InlineData("off", SummaryLevel.Paused, "Switched off")]
    [InlineData("error", SummaryLevel.Problem, "Something went wrong")]
    [InlineData("something_new", SummaryLevel.Warning, "Cannot check sharing")]   // it may well be on: no fault is known
    public void EveryOtherStateHasItsSentence(string state, SummaryLevel level, string headline)
    {
        SnowflakeSummary s = Summary(state);
        Assert.Equal(level, s.Level);
        Assert.Equal(headline, s.Headline);
        Assert.NotEmpty(s.Line);
    }

    [Fact]
    public void AnOpenFirstConnectionIsCountedOnlyOnce()
    {
        // seen on a real PC 20 minutes after Set up: "Helping 2 people" beside "0 connections"
        SnowflakeReading open = new() { State = ProxyState.Running, ClientsNow = 2, DayConnections = 0, PeriodConnections = 0, DayKB = 8400 };
        Assert.All(SnowflakeSummary.Figures(open), f => Assert.Equal("2", f.Number));
        Assert.Equal("Helping 2 people now", SnowflakeSummary.Of(open).Headline);
        // one ends: the proxy counts it, and it is no longer connected, so the figures stay at 2
        SnowflakeReading oneEnded = open with { ClientsNow = 1, DayConnections = 1, PeriodConnections = 1 };
        Assert.All(SnowflakeSummary.Figures(oneEnded), f => Assert.Equal("2", f.Number));
        // paused, nobody is connected: only what ended is counted, whatever the page last said about people
        SnowflakeReading paused = oneEnded with { State = ProxyState.PausedByUser };
        Assert.All(SnowflakeSummary.Figures(paused), f => Assert.Equal("1", f.Number));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 1, 1)]
    [InlineData(3, 0, 3)]
    [InlineData(3, 4, 7)]
    [InlineData(long.MaxValue, 5, long.MaxValue)]   // never wraps round
    public void AFigureIsNeverFewerThanThePeopleConnectedNow(long ended, long now, long shown)
    {
        SnowflakeReading r = new() { State = ProxyState.Running, ClientsNow = now, DayConnections = ended, PeriodConnections = ended };
        foreach (SnowflakeSummary.Figure f in SnowflakeSummary.Figures(r))
        {
            Assert.Equal(((int)Math.Min(shown, int.MaxValue)).ToString("N0", CultureInfo.CurrentCulture), f.Number);
        }
    }

    [Fact]
    public void FiguresGiveTodayAndThisPeriodInPlainUnits()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(Page);
        string from = DateTimeOffset.FromUnixTimeSeconds(1795000000).ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
        IReadOnlyList<SnowflakeSummary.Figure> figures = SnowflakeSummary.Figures(r);
        Assert.Equal(2, figures.Count);
        // the number large and the unit small; the data is everything passed on in the period, open connections included, so it is a detail of its own, not the finished ones' traffic
        // 5 and 41 ended, and 3 people are connected now: each figure counts both
        Assert.Equal(new SnowflakeSummary.Figure("Today", "8", "350 KB data used", "8 connections today, 350 KB data used") { Data = "350 KB" }, figures[0]);
        Assert.Equal(new SnowflakeSummary.Figure("This month", "44", "4.6 MB data used", "44 connections this month, from " + from + ", 4.6 MB data used") { Data = "4.6 MB" }, figures[1]);
        Assert.Equal(new SnowflakeSummary.Figure("Today", "1", "350 KB data used", "1 connection today, 350 KB data used") { Data = "350 KB" }, SnowflakeSummary.Figures(r with { DayConnections = 1, ClientsNow = 0 })[0]);
        Assert.Equal("This month", SnowflakeSummary.Figures(r with { PeriodStart = null })[1].Label);
        Assert.Equal("This month", SnowflakeSummary.Figures(r with { PeriodStart = DateTimeOffset.Now.AddDays(30) })[1].Label);   // a clock that was ahead
        Assert.DoesNotContain("finished,", figures[0].Spoken, StringComparison.Ordinal);   // never "N finished, X": that reads as their traffic
    }

    // The second figure names the later of the period's start and the time the proxy's totals were first made.
    private static string SinceLabel(DateTimeOffset? periodStart, DateTimeOffset? totalsSince) =>
        SnowflakeSummary.Figures(new SnowflakeReading { State = ProxyState.Running, PeriodStart = periodStart, TotalsSince = totalsSince })[1].Label;

    // Counting from the period's own start reads "this month", with no date: a date there read as the day sharing began.
    private const string Month = "This month";

    private static string Day(DateTimeOffset t) => "S" + SnowflakeSummary.Together("since " + t.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture))[1..];

    [Fact]
    public void WithoutATotalsTimeThePeriodStartIsGiven()
    {
        // an older proxy, such as the 0.8.0 beta's, has no such line on its page
        Assert.Null(SnowflakeMetrics.Parse(Page).TotalsSince);
        DateTimeOffset start = DateTimeOffset.Now.AddDays(-10);
        Assert.Equal(Month, SinceLabel(start, null));
        Assert.Equal("This month", SinceLabel(null, null));
    }

    [Fact]
    public void TotalsFromBeforeThePeriodGiveItsStart()
    {
        DateTimeOffset start = DateTimeOffset.Now.AddDays(-5);
        Assert.Equal(Month, SinceLabel(start, start.AddDays(-40)));
        Assert.Equal(Month, SinceLabel(start, start));
    }

    [Fact]
    public void TotalsMadeMidPeriodGiveTheirOwnDay()
    {
        // a PC set up on the 5th of a period that started on the 1st says "Since 5 Dec", not "Since 1 Dec"
        DateTimeOffset start = DateTimeOffset.Now.AddDays(-9);
        DateTimeOffset made = start.AddDays(4);
        Assert.Equal(Day(made), SinceLabel(start, made));
        Assert.NotEqual(Month, SinceLabel(start, made));
        // read from the page
        string page = With("running", "sgc_snowflake_period_start_seconds 1795000000",
            $"sgc_snowflake_period_start_seconds {start.ToUnixTimeSeconds()}\nsgc_snowflake_totals_since_seconds {made.ToUnixTimeSeconds()}");
        SnowflakeReading r = SnowflakeMetrics.Parse(page);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(made.ToUnixTimeSeconds()), r.TotalsSince);
        Assert.Equal(Day(made), SnowflakeSummary.Figures(r)[1].Label);
        // a time in the future is a clock that was ahead: the period's start, as before
        Assert.Equal(Month, SinceLabel(start, DateTimeOffset.Now.AddDays(30)));
        Assert.Equal(Month, SinceLabel(start, DateTimeOffset.Now.AddDays(1).AddMinutes(-1)));
        // with no period start there is no date to give
        Assert.Equal("This month", SinceLabel(null, made));
    }

    [Fact]
    public void TotalsAheadOfTheClockGiveThePeriodStart()
    {
        // a clock a few hours ahead when the totals were made (the wrong time zone at set-up) would name a day after counting began,
        // the next day when those hours cross midnight: no time later than now is named
        DateTimeOffset start = DateTimeOffset.Now.AddDays(-9);
        foreach (TimeSpan ahead in new[] { TimeSpan.FromMinutes(5), TimeSpan.FromHours(3), TimeSpan.FromHours(23) })
        {
            Assert.Equal(Month, SinceLabel(start, DateTimeOffset.Now.Add(ahead)));
        }
        // read from the page
        DateTimeOffset made = DateTimeOffset.Now.AddHours(3);
        string page = With("running", "sgc_snowflake_period_start_seconds 1795000000",
            $"sgc_snowflake_period_start_seconds {start.ToUnixTimeSeconds()}\nsgc_snowflake_totals_since_seconds {made.ToUnixTimeSeconds()}");
        Assert.Equal(Month, SnowflakeSummary.Figures(SnowflakeMetrics.Parse(page))[1].Label);
        // a time just gone is named
        DateTimeOffset gone = DateTimeOffset.Now.AddMinutes(-1);
        Assert.Equal(Day(gone), SinceLabel(start, gone));
    }

    [Fact]
    public void OnlyTheCardsDateIsKeptOnOneLine()
    {
        string nb = ((char)0xA0).ToString();
        Assert.Equal("since 5" + nb + "Dec", SnowflakeSummary.Together("since 5 Dec"));
        Assert.Equal("since 5" + nb + "dic." + nb + "2026", SnowflakeSummary.Together("since 5 dic. 2026"));
        Assert.Equal("today", SnowflakeSummary.Together("today"));
        Assert.Equal("this month", SnowflakeSummary.Together("this month"));
    }

    [Fact]
    public void TheSecondFiguresDateIsWrittenAsBefore()
    {
        // the label's form does not change: "Since", a space, the day without a leading zero and the short month, as Windows writes them
        DateTimeOffset start = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        DateTimeOffset made = new(2026, 12, 5, 9, 30, 0, TimeSpan.Zero);
        string want = "since " + made.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
        Assert.Equal("S" + SnowflakeSummary.Together(want)[1..], SinceLabel(start, made));
        Assert.Matches("^Since [1-9][0-9]?" + (char)0xA0 + "[A-Z][a-z]{2}$", SinceLabel(start, made));   // en-AU: "Since 5 Dec", the date kept on one line
        Assert.StartsWith("1 connection " + want + ", ", SnowflakeSummary.Figures(new SnowflakeReading { PeriodStart = start, TotalsSince = made, PeriodConnections = 1 })[1].Spoken, StringComparison.Ordinal);
        // the period's own start is "this month" on the card, and a screen reader says the date too
        string startDay = start.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
        SnowflakeSummary.Figure month = SnowflakeSummary.Figures(new SnowflakeReading { PeriodStart = start, PeriodConnections = 1 })[1];
        Assert.Equal("This month", month.Label);
        Assert.Equal("1 connection this month, from " + startDay + ", 0 KB data used", month.Spoken);
    }

    [Fact]
    public void AStopSaysWhatItCameToAndThatItStays()
    {
        SnowflakeSummary s = Summary("paused_user");
        Assert.Equal(SummaryLevel.Paused, s.Level);
        Assert.Equal("It stays off until you start it.", s.Line);
        Assert.Empty(s.More);
    }

    [Fact]
    public void ASwitchedOffProxyHasAButtonAndSaysSo()
    {
        SnowflakeSummary s = Summary("off");
        Assert.Equal("Nobody can connect through this PC.", s.Line);
        Assert.Empty(s.More);   // the button wears the shield
        Assert.Equal(ControlAction.PutRight, SnowflakeServiceControl.ActionFor(SnowflakeMetrics.Parse(With("off"))));   // Start sharing, with the shield
        Assert.Equal(ControlAction.Stop, SnowflakeServiceControl.ActionFor(SnowflakeMetrics.Parse(With("running"))));
    }

    [Fact]
    public void AnErrorSaysWhereToGoWhenItKeepsHappening()
    {
        SnowflakeSummary s = Summary("error");
        Assert.Equal("It tries again every 5 minutes.", s.Line);
        Assert.Equal("If this keeps happening, save a log file from About.", s.More);
        Assert.DoesNotContain("please report", s.More, StringComparison.OrdinalIgnoreCase);
    }

    private const string MonthUsed = "This month's data limit is used up.", ShareUsed = "Today's share of the data limit is used.";

    private const string EitherEnds = "Sharing continues at midnight, or when the next month starts.";

    private static SnowflakeSummary AtTotals(string state, long monthKB, long dayKB, long capKB) => Summary(state,
        "month_kb{dir=\"in\"} 1200", "month_kb{dir=\"in\"} 1000", "month_kb{dir=\"out\"} 3400", $"month_kb{{dir=\"out\"}} {monthKB - 1000}",
        "day_kb{dir=\"in\"} 100", "day_kb{dir=\"in\"} 100", "day_kb{dir=\"out\"} 250", $"day_kb{{dir=\"out\"}} {dayKB - 100}",
        "cap_kb 100000000", $"cap_kb {capKB}");

    /// <summary>The host reports paused_cap for the month's limit and for a day's share of it, so the totals say which, as <c>CapHit</c> does (state.go).</summary>
    [Theory]
    [InlineData(1_200_000, 500, MonthUsed)]
    [InlineData(1_000_000, 500, MonthUsed)]      // exactly the limit
    [InlineData(1_000_000, 33_333, MonthUsed)]   // both: the month's holds past midnight
    [InlineData(999_999, 33_333, ShareUsed)]     // exactly the share, a thirtieth rounded down
    [InlineData(400_000, 40_000, ShareUsed)]
    [InlineData(999_999, 33_332, "")]            // neither: a new day, month or limit has just begun
    public void ADataLimitPauseSaysWhichLimitItIsAndWhenItEnds(long monthKB, long dayKB, string which)
    {
        Assert.Equal(33_333, SnowflakeSettings.DailyShareKB(1));
        SnowflakeSummary s = AtTotals("paused_cap", monthKB, dayKB, 1_000_000);
        Assert.Equal((SummaryLevel.Paused, "Data limit reached", which), (s.Level, s.Headline, s.More));
        Assert.Equal(which switch
        {
            MonthUsed => "Sharing continues when the next month starts.",
            ShareUsed => "Sharing continues at midnight.",
            _ => EitherEnds,
        }, s.Line);
    }

    [Theory]
    [InlineData(1_200_000, 500)]
    [InlineData(400_000, 40_000)]
    [InlineData(999_999, 33_332)]
    public void ADataLimitPauseInAMonthStillToComeNamesNoDayItEnds(long monthKB, long dayKB)
    {
        SnowflakeReading reading = LimitReached(monthKB, dayKB);
        DateTimeOffset monthStart = reading.PeriodStart!.Value;
        SnowflakeSummary s = SnowflakeSummary.Of(reading, monthStart.AddDays(-40));
        Assert.Equal("Raise the data limit to go on sooner.", s.Line);
        Assert.Equal("The month was counted from a date still to come. Check this PC's date.", s.More);
        Assert.Equal("the data limit", s.About);
        Assert.Equal("An administrator has to raise the data limit.", s.WithoutTheButtons().Line);
    }

    [Fact]
    public void AMonthThatStartsWithinADayIsAChangeOfTimeZone()
    {
        SnowflakeReading reading = LimitReached(1_200_000, 500);
        SnowflakeSummary s = SnowflakeSummary.Of(reading, reading.PeriodStart!.Value.AddHours(-23));
        Assert.Equal(MonthUsed, s.More);
    }

    private static SnowflakeReading LimitReached(long monthKB, long dayKB)
    {
        SnowflakeReading reading = SnowflakeMetrics.Parse(With("paused_cap"));
        return reading with { PeriodKB = monthKB, DayKB = dayKB, CapKB = 1_000_000 };
    }

    /// <summary>With the spread off the host pauses only for the month's limit: a day past a thirtieth of it is not a limit, before the pause or in it. The page does not carry the setting.</summary>
    [Fact]
    public void WithTheSpreadOffOnlyTheMonthsLimitIsNamed()
    {
        SnowflakeSummary running = AtTotals("running", 950_000, 900_000, 1_000_000);
        Assert.DoesNotContain("limit", running.Headline + running.Line, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(SnowflakeSummary.WorkingMore, running.More);
        SnowflakeSummary paused = AtTotals("paused_cap", 1_000_000, 950_000, 1_000_000);
        Assert.Equal(MonthUsed, paused.More);
        Assert.DoesNotContain("midnight", paused.Line, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ADataLimitPauseWithoutTheTotalsNamesNeither()
    {
        SnowflakeSummary noTotals = Summary("paused_cap", "sgc_snowflake_month_kb", "x_month_kb", "sgc_snowflake_day_kb", "x_day_kb");
        SnowflakeSummary noLimit = Summary("paused_cap", "sgc_snowflake_cap_kb 100000000", "x_cap_kb 1");
        foreach (SnowflakeSummary s in new[] { noTotals, noLimit, AtTotals("paused_cap", 4600, 350, 0) })
        {
            Assert.Equal(EitherEnds, s.Line);
            Assert.Empty(s.More);
        }
    }

    // ---- pause on a metered connection

    [Fact]
    public void APauseForAMeteredConnectionIsItsOwnState() =>
        Assert.Equal(ProxyState.PausedOnMetered, SnowflakeMetrics.Parse(With("paused_metered")).State);

    [Theory]
    [InlineData("unchecked", ConnectionCost.NotChecked)]
    [InlineData("unmetered", ConnectionCost.Unmetered)]
    [InlineData("metered", ConnectionCost.Metered)]
    [InlineData("no_network", ConnectionCost.NoNetwork)]
    [InlineData("unknown", ConnectionCost.Unknown)]
    [InlineData("something_new", ConnectionCost.Unknown)]
    public void WhatWindowsSaidAboutTheConnectionIsRead(string cost, ConnectionCost expected) =>
        Assert.Equal(expected, SnowflakeMetrics.Parse(Page + "\nsgc_snowflake_connection_cost{cost=\"" + cost + "\"} 1\n").ConnectionCost);

    [Fact]
    public void AnOlderPageHasNoConnectionCost() =>
        Assert.Equal(ConnectionCost.NotReported, SnowflakeMetrics.Parse(Page).ConnectionCost);
}
