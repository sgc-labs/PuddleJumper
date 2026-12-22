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
    }

    [Theory]
    [InlineData("starting", ProxyState.Starting)]
    [InlineData("running", ProxyState.Running)]
    [InlineData("paused_user", ProxyState.PausedByUser)]
    [InlineData("paused_battery", ProxyState.PausedOnBattery)]
    [InlineData("paused_metered", ProxyState.PausedOnMetered)]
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
        Assert.Equal("Start it to share again.", s.Line);
        Assert.DoesNotContain("service", s.Line + s.More, StringComparison.OrdinalIgnoreCase);   // a beginner is never told to start a Windows service
    }

    [Fact]
    public void NotStayingAndReadyToStartHaveTheirOwnWords()
    {
        Assert.Equal("Did not stay on", SnowflakeSummary.NotStaying.Headline);
        Assert.Equal("Start it again.", SnowflakeSummary.NotStaying.Line);
        Assert.Equal("Ready to start", SnowflakeSummary.ReadyToStart.Headline);
        Assert.Equal("People whose internet is censored will connect through this PC. They can see its internet address.", SnowflakeSummary.ReadyToStart.Line);
        Assert.Contains("until you press Stop sharing", SnowflakeSummary.ReadyToStart.More, StringComparison.Ordinal);   // it carries on after a restart: said before the first start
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
        Assert.Equal((SummaryLevel.Good, "Helping 3 people", SnowflakeSummary.HelpingLine), (s.Level, s.Headline, s.Line));
        Assert.Equal("Helping 1 person", Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 1").Headline);
    }

    [Fact]
    public void RunningWithNoOneIsReady()
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0");
        Assert.Equal((SummaryLevel.Good, "Ready to share", "Waiting for someone to connect."), (s.Level, s.Headline, s.Line));
    }

    private const string StricterRouter = "Your router only lets in connections it is expecting, as most home routers do. So Puddle Jumper can help some people but not others. Nothing is wrong, and nothing needs changing.";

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
        Assert.Equal(people == 0 ? "Ready to share" : "Helping 3 people", s.Headline);
        Assert.Equal("Your network limits who you can help.", s.Line);
        Assert.Equal(StricterRouter + SnowflakeSummary.WorkingMore, s.More);
        Assert.InRange(s.Line.Split(' ').Length, 1, 8);
        foreach (string word in new[] { "visitor", "kinds", "warning", "fault.", "NAT" }) { Assert.DoesNotContain(word, s.Headline + " " + s.Line, StringComparison.OrdinalIgnoreCase); }
        Assert.Contains("Nothing is wrong, and nothing needs changing.", s.More, StringComparison.Ordinal);   // what is limited, and that there is nothing to do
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
    public void OpenAndUntestedNetworksSayTheirOwnThing()
    {
        Assert.Equal("Your network does not limit who can connect." + SnowflakeSummary.WorkingMore, Summary("running", "type=\"open\"", "type=\"open\"").More);
        Assert.Equal("Puddle Jumper does not know yet what your network allows." + SnowflakeSummary.WorkingMore, Summary("running", "type=\"open\"", "type=\"unknown\"").More);   // true before the first test and after one that failed
        foreach (string type in new[] { "open", "moderate", "strict", "unknown" })
        {
            string all = Summary("running", "type=\"open\"", $"type=\"{type}\"").More;
            Assert.DoesNotContain("visitor", all, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("kinds", all, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ALimitedNetworkIsNotLostWhenAServerDidNotAnswerEither()
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "type=\"open\"", "type=\"strict\"", "sgc_snowflake_broker_ok 1", "sgc_snowflake_broker_ok 0");
        Assert.Equal(SummaryLevel.Warning, s.Level);   // the server is the warning; the router stays a note
        Assert.EndsWith(StricterRouter, s.More, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRouterNoteStaysWhenTheBrokerFailsWhileHelping()
    {
        // The warning with people connected builds its Learn more on its own (no advice to check the connection): the router's note must be in it too.
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 2", "type=\"open\"", "type=\"moderate\"", "sgc_snowflake_broker_ok 1", "sgc_snowflake_broker_ok 0");
        Assert.Equal((SummaryLevel.Warning, "Helping 2 people"), (s.Level, s.Headline));
        Assert.EndsWith(StricterRouter, s.More, StringComparison.Ordinal);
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

    // The proxy library (v2.15.4) says open, moderate or strict (proxy/lib/snowflake.go:1001, 1017, 1021); its older words are read too.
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
    [InlineData("open", SummaryLevel.Good, "Ready to share")]
    [InlineData("unrestricted", SummaryLevel.Good, "Ready to share")]
    [InlineData("unknown", SummaryLevel.Good, "Ready to share")]   // not found out yet is no reason to warn
    public void AnOpenOrUnknownNetworkIsNotWarnedAbout(string type, SummaryLevel level, string headline)
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "type=\"open\"", $"type=\"{type}\"");
        Assert.Equal((level, headline), (s.Level, s.Headline));
    }

    // with outbound UDP blocked the window said "Ready to share" while every person sent here failed to connect
    [Theory]
    [InlineData("open")]
    [InlineData("restricted")]
    public void SixUnreachedPeopleInARowAreAWarning(string type)
    {
        SnowflakeSummary Unopened(int n, int people = 0, string broker = "1") => Summary("running", "sgc_snowflake_clients 3",
            $"sgc_snowflake_clients {people}\nsgc_snowflake_unopened_in_a_row {n}", "type=\"open\"", $"type=\"{type}\"", "sgc_snowflake_broker_ok 1", $"sgc_snowflake_broker_ok {broker}");
        Assert.Equal(6, SnowflakeMetrics.Parse(With("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0\nsgc_snowflake_unopened_in_a_row 6")).UnopenedInARow);
        Assert.Equal(0, SnowflakeMetrics.Parse(With("running")).UnopenedInARow);   // a proxy from before it does not say: never a warning
        Assert.Equal((SummaryLevel.Good, "Ready to share"), (Unopened(5).Level, Unopened(5).Headline));   // a stricter router alone sees a few fail
        SnowflakeSummary s = Unopened(6);
        Assert.Equal((SummaryLevel.Warning, "Connections are failing", "People cannot reach this PC just now."), (s.Level, s.Headline, s.Line));
        Assert.StartsWith("The last 6 people the Tor Project sent to this PC could not connect to it. A firewall, an antivirus or a VPN on this PC,", s.More, StringComparison.Ordinal);
        Assert.Contains("the warning goes once someone connects.", s.More, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing is wrong", s.More, StringComparison.Ordinal);   // the stricter-router sentence would contradict the warning, even when the network tested strict
        Assert.EndsWith("Puddle Jumper keeps trying, and the warning goes once someone connects.", s.More, StringComparison.Ordinal);
        Assert.Equal("Helping 1 person", Unopened(6, people: 1).Headline);   // someone did reach it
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
        Assert.EndsWith("If this lasts an hour, your network, your internet provider, a firewall or an antivirus may be blocking it.", s.More, StringComparison.Ordinal);
    }

    [Fact]
    public void ANoAnswerWarningSaysWhatToCheckIfItLasts()
    {
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "sgc_snowflake_bridge_ok 1", "sgc_snowflake_bridge_ok 0");
        Assert.Contains("This usually clears by itself.", s.More, StringComparison.Ordinal);
        Assert.EndsWith("your network, your internet provider, a firewall or an antivirus may be blocking it.", s.More, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedBridgeCheckSaysWhenItIsTriedAgain()
    {
        long at = DateTimeOffset.Now.ToUnixTimeSeconds() + 600;
        SnowflakeSummary s = Summary("running", "sgc_snowflake_clients 3", "sgc_snowflake_clients 0", "sgc_snowflake_bridge_ok 1", "sgc_snowflake_bridge_ok 0", "sgc_snowflake_bridge_retry_at_seconds 0", "sgc_snowflake_bridge_retry_at_seconds " + at.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(SummaryLevel.Warning, s.Level);
        Assert.Contains("did not answer", s.More, StringComparison.Ordinal);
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
        Assert.Equal("Helping 3 people", s.Headline);
        Assert.Equal("New people cannot connect just now.", s.Line);
        Assert.DoesNotContain("internet connection", s.More, StringComparison.Ordinal);   // people are connected, so this PC is online: no advice to check it
        Assert.Equal(SummaryLevel.Warning, Summary("running", "sgc_snowflake_bridge_ok 1", "sgc_snowflake_bridge_ok 0").Level);
    }

    [Fact]
    public void NoSentenceNamesAWindowsServiceOrTorJargon()
    {
        foreach (string state in new[] { "starting", "running", "paused_user", "paused_battery", "paused_metered", "paused_cap", "off", "error", "x" })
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

    private const string MeteredLine = "This is a limited-data connection. Sharing will continue when it is not.";

    [Fact]
    public void TheMeteredPauseGivesItsReasonUnderPaused()
    {
        SnowflakeSummary s = Summary("paused_metered");
        Assert.Equal("Paused", s.Headline);
        Assert.Equal(MeteredLine, s.Line);
    }

    [Fact]
    public void EveryHeadlineAndLineKeepToTheWordLimits()
    {
        List<SnowflakeSummary> all = [SnowflakeSummary.Of(null), SnowflakeSummary.Looking, SnowflakeSummary.StartingUp, SnowflakeSummary.NotStaying, SnowflakeSummary.SharingWithoutNumbers, SnowflakeSummary.ProgramMissing, SnowflakeSummary.ProgramAndCopyMissing,
            SnowflakeSummary.NeedsPuttingRight, SnowflakeSummary.SwitchedOff, SnowflakeSummary.Stopped(new StopFound(true)), SnowflakeSummary.Stopped(new StopFound(false)), SnowflakeSummary.ReadyToStart.NeedingAnAdministrator()];
        foreach (string state in new[] { "starting", "running", "paused_user", "paused_battery", "paused_metered", "paused_cap", "off", "error", "x" })
        {
            foreach (string replace in new[] { string.Empty, "sgc_snowflake_broker_ok 1|sgc_snowflake_broker_ok 0", "sgc_snowflake_bridge_ok 1|sgc_snowflake_bridge_ok 0", "type=\"open\"|type=\"strict\"", "sgc_snowflake_clients 3|sgc_snowflake_clients 0" })
            {
                all.Add(replace.Length == 0 ? Summary(state) : Summary(state, replace.Split('|')));
            }
        }
        // what a standard account is told where it gets no button
        all.AddRange([SnowflakeSummary.ProgramMissing.NeedingAnAdministrator(), Summary("off").NeedingAnAdministrator(), SnowflakeSummary.NotAnsweringYet.WithoutTheButtons(), SnowflakeSummary.Of(null).WithoutTheButtons(),
            SnowflakeSummary.NotStaying.WithoutTheButtons(), SnowflakeSummary.NotRunningYet.WithoutTheButtons(), SnowflakeSummary.StartingSoon.WithoutTheButtons(), Summary("paused_user").WithoutTheButtons(), SnowflakeSummary.ReadyToStart.WithoutTheButtons()]);
        foreach (SnowflakeSummary s in all)
        {
            Assert.InRange(s.Headline.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 1, 5);
            // the metered pause says why and what comes next: the one line over eight
            if (s.Line != MeteredLine) { Assert.InRange(s.Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 0, 8); }
            Assert.False(s.Headline.EndsWith('.'), s.Headline);   // a headline is not a sentence
        }
    }

    [Theory]
    [InlineData("starting", SummaryLevel.Paused, "Starting up")]
    [InlineData("paused_user", SummaryLevel.Paused, "Stopped")]   // its line is checked on its own below
    [InlineData("paused_battery", SummaryLevel.Paused, "Paused on battery")]
    [InlineData("paused_metered", SummaryLevel.Paused, "Paused")]
    [InlineData("paused_cap", SummaryLevel.Paused, "Paused for now")]
    [InlineData("off", SummaryLevel.Paused, "Switched off")]
    [InlineData("error", SummaryLevel.Problem, "Something went wrong")]
    [InlineData("something_new", SummaryLevel.Problem, "Needs an update")]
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
        Assert.Equal("Helping 2 people", SnowflakeSummary.Of(open).Headline);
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
        Assert.Equal(new SnowflakeSummary.Figure("Connections today", "8", "350 KB data used", "8 connections today, 350 KB data used"), figures[0]);
        Assert.Equal(new SnowflakeSummary.Figure("Connections this month", "44", "4.6 MB data used", "44 connections this month, from " + from + ", 4.6 MB data used"), figures[1]);
        Assert.Equal(new SnowflakeSummary.Figure("Connections today", "1", "350 KB data used", "1 connection today, 350 KB data used"), SnowflakeSummary.Figures(r with { DayConnections = 1, ClientsNow = 0 })[0]);
        Assert.Equal("Connections this month", SnowflakeSummary.Figures(r with { PeriodStart = null })[1].Label);
        Assert.Equal("Connections this month", SnowflakeSummary.Figures(r with { PeriodStart = DateTimeOffset.Now.AddDays(30) })[1].Label);   // a clock that was ahead
        Assert.DoesNotContain("finished,", figures[0].Spoken, StringComparison.Ordinal);   // never "N finished, X": that reads as their traffic
    }

    // The second figure names the later of the period's start and the time the proxy's totals were first made.
    private static string SinceLabel(DateTimeOffset? periodStart, DateTimeOffset? totalsSince) =>
        SnowflakeSummary.Figures(new SnowflakeReading { State = ProxyState.Running, PeriodStart = periodStart, TotalsSince = totalsSince })[1].Label;

    // Counting from the period's own start reads "this month", with no date: a date there read as the day sharing began.
    private const string Month = "Connections this month";

    private static string Day(DateTimeOffset t) => "Connections " + SnowflakeSummary.Together("since " + t.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture));

    [Fact]
    public void WithoutATotalsTimeThePeriodStartIsGiven()
    {
        // an older proxy, such as the 0.8.0 beta's, has no such line on its page
        Assert.Null(SnowflakeMetrics.Parse(Page).TotalsSince);
        DateTimeOffset start = DateTimeOffset.Now.AddDays(-10);
        Assert.Equal(Month, SinceLabel(start, null));
        Assert.Equal("Connections this month", SinceLabel(null, null));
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
        // a PC set up on the 5th of a period that started on the 1st says "Connections since 5 Dec", not "Connections since 1 Dec"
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
        Assert.Equal("Connections this month", SinceLabel(null, made));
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
        string want = "Connections since " + made.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
        Assert.Equal("Connections " + SnowflakeSummary.Together(want["Connections ".Length..]), SinceLabel(start, made));
        Assert.Matches("^Connections since [1-9][0-9]?" + (char)0xA0 + "[A-Z][a-z]{2}$", SinceLabel(start, made));   // en-AU: "Connections since 5 Dec", the date kept on one line
        Assert.StartsWith("1 connection " + want["Connections ".Length..] + ", ", SnowflakeSummary.Figures(new SnowflakeReading { PeriodStart = start, TotalsSince = made, PeriodConnections = 1 })[1].Spoken, StringComparison.Ordinal);
        // the period's own start is "this month" on the card, and a screen reader says the date too
        string startDay = start.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
        SnowflakeSummary.Figure month = SnowflakeSummary.Figures(new SnowflakeReading { PeriodStart = start, PeriodConnections = 1 })[1];
        Assert.Equal("Connections this month", month.Label);
        Assert.Equal("1 connection this month, from " + startDay + ", 0 KB data used", month.Spoken);
    }

    [Fact]
    public void AStopSaysWhatItCameToAndThatItStays()
    {
        SnowflakeSummary s = Summary("paused_user");
        Assert.Equal(SummaryLevel.Paused, s.Level);
        Assert.Equal("It stays off until you start it.", s.Line);
        Assert.Equal("Anyone who was being helped was moved to another volunteer's computer. After you press Start sharing, it can take a few minutes to start again.", s.More);
    }

    [Fact]
    public void ASwitchedOffProxyHasAButtonAndSaysSo()
    {
        SnowflakeSummary s = Summary("off");
        Assert.Equal("Sharing is switched off on this PC.", s.Line);
        Assert.Equal("Windows asks for your permission first.", s.More);
        Assert.Equal(ControlAction.PutRight, SnowflakeServiceControl.ActionFor(SnowflakeMetrics.Parse(With("off"))));   // Start sharing, with the shield
        Assert.Equal(ControlAction.Stop, SnowflakeServiceControl.ActionFor(SnowflakeMetrics.Parse(With("running"))));
    }

    [Fact]
    public void AnErrorSaysWhereToGoWhenItKeepsHappening()
    {
        SnowflakeSummary s = Summary("error");
        Assert.Equal("It tries again every 5 minutes.", s.Line);
        Assert.Equal("If this keeps happening, press Save a log file, then give the file to whoever is helping you.", s.More);
        Assert.DoesNotContain("please report", s.More, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ADataLimitPauseNamesBothMidnightAndANewMonth()
    {
        // the host reports paused_cap for the month's limit and for a day's share of it ("Spread it across the month"), so the sentence is true of both
        SnowflakeSummary s = Summary("paused_cap");
        Assert.Equal("The data limit is used up.", s.Line);
        Assert.Equal("It continues at midnight, or when the next month starts.", s.More);   // not tied to the spread: the month's limit can be the one used up with it on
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
