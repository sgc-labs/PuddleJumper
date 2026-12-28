// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Net.NetworkInformation;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// What the app says of this PC while sharing is on: that it is offline, that Windows Firewall is off or stops the sharing program. Each is said only where Windows' answers leave no doubt.
/// </summary>
public sealed class PcStateTests
{
    private const string Program = @"C:\ProgramData\SGC Labs\Snowflake\sgc-snowflake.exe", Service = "SgcSnowflake";
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private static SnowflakeReading Reading(long people = 0, bool broker = true, bool bridge = true, long unopened = 0, ProxyState state = ProxyState.Running) =>
        new() { State = state, ClientsNow = people, NatType = "open", BrokerOk = broker, BridgeOk = bridge, UnopenedInARow = unopened };

    private static FirewallState Wall(FirewallProfiles current = FirewallProfiles.Private, FirewallProfiles off = FirewallProfiles.None, LocalRulesUse rules = LocalRulesUse.Used) =>
        new() { Current = current, On = current & ~off, Off = off, LocalRules = rules };

    // ---- the firewall is off ----

    /// <summary>What is really in force: on or off for each kind of network, with rules made on this PC used or not.</summary>
    private static Func<FirewallProfiles, ActiveProfile> InForce(bool? on, bool? local = true) => _ => new(on, local);

    [Fact]
    public void OffIsSaidOnlyWhereItIsReallyOffForEveryNetwork()
    {
        const FirewallProfiles Home = FirewallProfiles.Private, Two = FirewallProfiles.Private | FirewallProfiles.Public;
        static FirewallOff Of(FirewallState? wall, bool? on = false, bool? another = false) => WindowsPcState.OffOf(wall, InForce(on), () => another);
        Assert.Equal(FirewallOff.Off, Of(Wall(off: Home)));
        Assert.Equal(FirewallOff.Off, Of(Wall(Two, off: Two)));
        Assert.Equal(FirewallOff.AnotherIsOn, Of(Wall(off: Home), another: true));
        Assert.Equal(FirewallOff.OffAndNoMoreKnown, Of(Wall(off: Home), another: null));
        Assert.Equal(FirewallOff.No, Of(Wall(Two, off: FirewallProfiles.Public)));   // off for one of two networks: "is off" would not be true
        Assert.Equal(FirewallOff.No, Of(Wall(off: Home), on: true));                 // a policy turns it on, whatever this PC's own setting says
        Assert.Equal(FirewallOff.No, Of(Wall(off: Home), on: null));
        Assert.Equal(FirewallOff.No, Of(Wall(), another: true));
        Assert.Equal(FirewallOff.No, Of(null));
        Assert.Equal(FirewallOff.No, Of(new FirewallState()));
        Assert.Equal(FirewallOff.No, WindowsPcState.OffOf(Wall(), _ => throw new InvalidOperationException("asked for nothing"), () => throw new InvalidOperationException("asked for nothing")));   // on: nothing more is asked
        Assert.Equal(FirewallOff.No, WindowsPcState.OffOf(Wall(Two, off: Two), p => new(p == Home, true), () => false));
    }

    /// <summary>
    /// Where another firewall is on, or a policy turns Windows' own on, Windows is not asked the two slow questions at every look: they are asked again after two minutes, or once its quick
    /// answer changes. An answer that asks the person to do something, or that may change by itself in a moment, is never kept.
    /// </summary>
    [Fact]
    public void AnswersThatStaySoAreAskedForNowAndThen()
    {
        long clock = 1000;
        int asked = 0;
        bool? on = false, another = true;
        KeptFirewallAnswer kept = new(() => clock);
        FirewallOff Look(FirewallState? wall) => kept.Of(wall, _ => { asked++; return new(on, true); }, () => another);
        FirewallState off = Wall(off: FirewallProfiles.Private);

        Assert.Equal((FirewallOff.AnotherIsOn, 1), (Look(off), asked));
        clock += 119_999;
        Assert.Equal((FirewallOff.AnotherIsOn, 1), (Look(Wall(off: FirewallProfiles.Private)), asked));   // the same quick answer, read again
        another = false;                                                                 // the other firewall was turned off
        clock += 1;
        Assert.Equal((FirewallOff.Off, 2), (Look(off), asked));
        another = true;                                                                  // it was only starting: seen at the next look
        Assert.Equal((FirewallOff.AnotherIsOn, 3), (Look(off), asked));
        Assert.Equal((FirewallOff.No, 3), (Look(Wall()), asked));                        // Windows' own is turned on: seen at the next look, with nothing slow asked
        Assert.Equal((FirewallOff.AnotherIsOn, 4), (Look(off), asked));
        Assert.Equal((FirewallOff.AnotherIsOn, 5), (Look(Wall(FirewallProfiles.Public, off: FirewallProfiles.Public)), asked));   // another network

        another = null;                                                                  // Windows does not say
        Assert.Equal((FirewallOff.OffAndNoMoreKnown, 6), (Look(off), asked));
        on = null;
        Assert.Equal((FirewallOff.No, 7), (Look(off), asked));
        on = true;                                                                       // a policy turns it on
        Assert.Equal((FirewallOff.No, 8), (Look(off), asked));
        Assert.Equal((FirewallOff.No, 8), (Look(off), asked));
        clock += 120_000;
        Assert.Equal((FirewallOff.No, 9), (Look(off), asked));
        Assert.Equal((FirewallOff.No, 9), (Look(null), asked));
    }

    /// <summary>Windows' own firewall is told by its settings program, not by its name, which Windows translates.</summary>
    [Fact]
    public void OnlyAnotherMakersFirewallThatIsOnCountsAsAnother()
    {
        (int, string?) windows = (0, @"%windir%\system32\firewall.cpl"), other = (0, @"C:\Program Files\Other\other.exe");
        Assert.False(WindowsPcState.IsAnother([]));
        Assert.False(WindowsPcState.IsAnother([windows]));
        Assert.False(WindowsPcState.IsAnother([windows, (1, other.Item2), (2, other.Item2), (3, other.Item2)]));   // off, snoozed, expired
        Assert.False(WindowsPcState.IsAnother([(0, null), (0, " ")]));   // not told what it is
        Assert.True(WindowsPcState.IsAnother([windows, other]));
    }

    // ---- a rule that stops the sharing program ----

    private static FirewallRule Rule(string? program = Program, int protocol = 256) => new("Blocked by a person", true, 2, 0, 0x7FFFFFFF, protocol, program, null, "*", "*", null, null, "All");

    /// <summary>The kinds of traffic a rule is found to stop: "tcp", "udp", both or neither.</summary>
    private static string Blocked(FirewallRule rule, FirewallState? wall = null, Func<FirewallProfiles, ActiveProfile>? inForce = null) =>
        WindowsPcState.BlockedOf(wall ?? Wall(), inForce ?? InForce(true), () => [rule], Program, Service) is var found ? (found.Tcp is null ? string.Empty : "tcp") + (found.Udp is null ? string.Empty : "udp") : string.Empty;

    [Fact]
    public void ARuleIsNamedOnlyWhenItStopsAllTheProgramSends()
    {
        const string Both = "tcpudp";
        Assert.Equal(Both, Blocked(Rule()));
        Assert.Equal(Both, Blocked(Rule(Program.ToUpperInvariant())));
        Assert.Equal(Both, Blocked(Rule(null)));                                     // for every program
        Assert.Equal(Both, Blocked(Rule() with { Service = Service }));
        Assert.Equal(Both, Blocked(Rule() with { RemotePorts = "*", LocalPorts = "*" }));
        Assert.Equal("tcp", Blocked(Rule(protocol: 6)));
        Assert.Equal("udp", Blocked(Rule(protocol: 17)));
        foreach (FirewallRule narrower in new[]
        {
            Rule(@"C:\Other\other.exe"), Rule(protocol: 1), Rule() with { Enabled = false }, Rule() with { Direction = 1 }, Rule() with { Action = 1 },
            Rule() with { Service = "*" }, Rule() with { Service = "Other" }, Rule() with { RemoteAddresses = SnowflakeProxy.HomeNetworkAddresses }, Rule() with { RemoteAddresses = "2001:db8::/32" },
            Rule() with { LocalAddresses = "192.0.2.1" }, Rule() with { RemotePorts = "443" }, Rule() with { LocalPorts = "5000" }, Rule() with { InterfaceTypes = "Wireless" },
            Rule() with { OnlySome = true }, Rule(null) with { OnlySome = true }, Rule() with { Profiles = (int)FirewallProfiles.Public },
        })
        {
            Assert.Equal(string.Empty, Blocked(narrower));
        }
    }

    /// <summary>A rule read before is named only when it is still there on a second read; rules just read are not read twice.</summary>
    [Fact]
    public void AKeptRuleThatIsGoneIsNotNamed()
    {
        FirewallRule rule = Rule();
        Assert.Equal((default, 2), Look(kept: true, first: [rule], second: []));
        Assert.Equal((new FirewallBlock(rule.Name, rule.Name), 2), Look(kept: true, first: [rule], second: [rule]));
        Assert.Equal((new FirewallBlock(rule.Name, rule.Name), 1), Look(kept: false, first: [rule], second: []));
        Assert.Equal((default, 1), Look(kept: true, first: [], second: [rule]));

        static (FirewallBlock, int) Look(bool kept, FirewallRule[] first, FirewallRule[] second)
        {
            int reads = 0;
            FirewallBlock found = WindowsPcState.BlockedNow(again => { reads++; return again ? (second, false) : (first, kept); }, rules => WindowsPcState.BlockedOf(Wall(), InForce(true), rules, Program, Service));
            return (found, reads);
        }
    }

    [Fact]
    public void ARuleIsNotNamedWhereTheFirewallMayNotUseIt()
    {
        FirewallProfiles two = FirewallProfiles.Private | FirewallProfiles.Public;
        foreach (FirewallState wall in new[] { Wall(off: FirewallProfiles.Private), Wall(two, off: FirewallProfiles.Public), new FirewallState() })
        {
            Assert.Equal(string.Empty, Blocked(Rule(), wall));
        }
        foreach (Func<FirewallProfiles, ActiveProfile> inForce in new[] { InForce(false), InForce(null), InForce(true, false), InForce(true, null) })
        {
            Assert.Equal(string.Empty, Blocked(Rule(), inForce: inForce));   // a policy turns it off, or has it ignore rules made on this PC
        }
        Assert.Equal(default, WindowsPcState.BlockedOf(null, InForce(true), () => [Rule()], Program, Service));
        Assert.Equal("tcpudp", Blocked(Rule(), Wall(two)));
        Assert.Equal(string.Empty, Blocked(Rule() with { Profiles = (int)FirewallProfiles.Private }, Wall(two)));   // for one of the two networks
        Assert.Equal(new FirewallBlock("First", "Second"), WindowsPcState.BlockedOf(Wall(), InForce(true), () => [Rule(@"C:\Other\other.exe") with { Name = "Not it" }, Rule(protocol: 6) with { Name = "First" }, Rule(protocol: 17) with { Name = "Second" }], Program, Service));
        _ = WindowsPcState.BlockedOf(Wall(), _ => throw new InvalidOperationException("asked for nothing"), () => [], Program, Service);   // no rule: nothing more is asked
    }

    /// <summary>A rule as Windows gives it, made in memory and never added to the firewall: every part is read from its own place.</summary>
    [Fact]
    public void ARuleOfWindowsIsReadPartByPart()
    {
        dynamic made = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", throwOnError: true)!)!;
        made.Name = "A test's own";
        made.ApplicationName = Program;
        made.Direction = 2;
        made.Action = 0;
        made.Enabled = true;
        made.Profiles = 2;
        made.Protocol = 6;
        made.RemotePorts = "443";
        FirewallRule read = WindowsPcState.RuleOf(made);
        Assert.Equal(("A test's own", true, 2, 0, 2, 6, Program, "443", "All", false), (read.Name, read.Enabled, read.Direction, read.Action, read.Profiles, read.Protocol, read.Program, read.RemotePorts, read.InterfaceTypes, read.OnlySome));
        Assert.Equal("*", read.RemoteAddresses);
        made.RemotePorts = "*";
        Assert.Equal("tcp", Blocked(WindowsPcState.RuleOf(made)));
        made.LocalAppPackageId = "S-1-15-2-1-2-3-4-5-6-7";   // a rule for one Store app names no program
        Assert.True(WindowsPcState.RuleOf(made).OnlySome);
        made.LocalAppPackageId = string.Empty;
        made.LocalUserAuthorizedList = "D:(A;;CC;;;BU)";
        Assert.True(WindowsPcState.RuleOf(made).OnlySome);
    }

    // ---- offline ----

    [Theory]
    [InlineData(WindowsPcState.Way.None, WindowsPcState.Way.None, 1, true)]
    [InlineData(WindowsPcState.Way.None, WindowsPcState.Way.None, 2, true)]      // a virtual adapter: local access only, and no way out
    [InlineData(WindowsPcState.Way.None, WindowsPcState.Way.None, 0, false)]     // Windows does not say: it is starting, or older than Windows 10 2004
    [InlineData(WindowsPcState.Way.None, WindowsPcState.Way.None, 3, false)]     // Windows says there is internet
    [InlineData(WindowsPcState.Way.None, WindowsPcState.Way.None, 4, false)]
    [InlineData(WindowsPcState.Way.There, WindowsPcState.Way.None, 1, false)]    // IPv4 only
    [InlineData(WindowsPcState.Way.None, WindowsPcState.Way.There, 1, false)]    // IPv6 only
    [InlineData(WindowsPcState.Way.There, WindowsPcState.Way.There, 2, false)]   // "no internet" may be a web filter's doing
    [InlineData(WindowsPcState.Way.NotKnown, WindowsPcState.Way.None, 1, false)]
    [InlineData(WindowsPcState.Way.None, WindowsPcState.Way.NotKnown, 1, false)]
    internal void OfflineMeansNoWayOutOverEitherFamily(WindowsPcState.Way v4, WindowsPcState.Way v6, int connectivity, bool offline)
    {
        Assert.Equal(offline, WindowsPcState.IsOffline(v4, v6, connectivity, WindowsPcState.ProxyUse.None));
        Assert.Equal(offline && connectivity == 1, WindowsPcState.IsOffline(v4, v6, connectivity, WindowsPcState.ProxyUse.LookedFor));   // it may be online through one it finds, unless there is no connection at all
        Assert.False(WindowsPcState.IsOffline(v4, v6, connectivity, WindowsPcState.ProxyUse.SetOrNotKnown));   // it may be online through the proxy
    }

    private const int HasWay = 0, NoWay = 1231;

    /// <summary>What is made of the way out when Windows names this adapter, on a PC with these.</summary>
    private static WindowsPcState.Way Named(uint named, params WindowsPcState.Adapter[] adapters) =>
        WindowsPcState.Route(System.Net.IPAddress.Parse("203.0.113.1"), _ => (HasWay, named), _ => adapters);

    [Theory]
    [InlineData(OperationalStatus.Down, WindowsPcState.Way.None)]             // the cable is out, or Wi-Fi is off
    [InlineData(OperationalStatus.NotPresent, WindowsPcState.Way.None)]
    [InlineData(OperationalStatus.LowerLayerDown, WindowsPcState.Way.None)]
    [InlineData(OperationalStatus.Up, WindowsPcState.Way.There)]
    [InlineData(OperationalStatus.Unknown, WindowsPcState.Way.There)]
    [InlineData(OperationalStatus.Dormant, WindowsPcState.Way.There)]         // comes up when something is sent
    [InlineData(OperationalStatus.Testing, WindowsPcState.Way.There)]
    internal void AnAdapterThatIsDownIsNoWayOut(OperationalStatus state, WindowsPcState.Way way)
    {
        WindowsPcState.Adapter named = new(7, state, HasWay);
        WindowsPcState.Adapter wifi = new(8, OperationalStatus.Down, HasWay);   // off, and Windows keeps its way
        WindowsPcState.Adapter inner = new(9, OperationalStatus.Up, NoWay);     // a virtual machine's switch
        Assert.Equal(way, Named(7, named));
        Assert.Equal(way, Named(7, wifi, inner, named));
    }

    [Theory]
    [InlineData(OperationalStatus.Up)]
    [InlineData(OperationalStatus.Unknown)]
    [InlineData(OperationalStatus.Dormant)]
    public void AnotherAdapterWithAWayOutIsOneWhicheverWindowsNames(OperationalStatus state)
    {
        WindowsPcState.Adapter down = new(7, OperationalStatus.Down, HasWay), live = new(9, state, HasWay);
        Assert.Equal(WindowsPcState.Way.There, Named(7, down, live));
        Assert.Equal(WindowsPcState.Way.There, Named(9, down, live));
    }

    [Theory]
    [InlineData(1231, true)]
    [InlineData(1232, true)]
    [InlineData(1168, true)]
    [InlineData(50, true)]       // no such family on this PC
    [InlineData(0, false)]
    [InlineData(2, false)]       // the adapter has just gone
    [InlineData(87, false)]
    public void OnlyAnAnswerThatSaysSoIsNoWay(int answer, bool none)
    {
        WindowsPcState.Adapter down = new(7, OperationalStatus.Down, HasWay), live = new(9, OperationalStatus.Up, answer);
        Assert.Equal(none ? WindowsPcState.Way.None : WindowsPcState.Way.There, Named(7, down, live));
        WindowsPcState.Way asked = WindowsPcState.Route(System.Net.IPAddress.Loopback, _ => (answer, 9), _ => [live]);
        Assert.Equal(answer == 0 ? WindowsPcState.Way.There : none ? WindowsPcState.Way.None : WindowsPcState.Way.NotKnown, asked);
    }

    [Fact]
    public void AnAdapterThatIsNoLongerThereSaysNothingOfTheWayOut()
    {
        Assert.Equal(WindowsPcState.Way.There, Named(7));
        Assert.Equal(WindowsPcState.Way.There, Named(7, new WindowsPcState.Adapter(8, OperationalStatus.Down, HasWay)));
    }

    [Fact]
    public void WindowsIsAskedForAWayOverEachAdapter()
    {
        IReadOnlyCollection<WindowsPcState.Adapter> found = [];
        _ = WindowsPcState.Route(System.Net.IPAddress.Loopback, _ => (HasWay, 1), address => found = WindowsPcState.Adapters(address));
        Assert.Contains(found, a => a is { State: OperationalStatus.Up, Answer: 0 });   // the PC's own, always there
    }

    /// <summary>The reads of Windows work, with no administrator; they change nothing. What they find is this PC's and is checked only for being an answer.</summary>
    [Fact]
    public void ThisPcIsReadWithoutAnAdministrator()
    {
        Assert.NotEmpty(WindowsPcState.Rules(all: true));                                          // every Windows has firewall rules
        ActiveProfile inForce = WindowsPcState.Active(FirewallProfiles.Public);
        Assert.NotNull(inForce.On);
        Assert.NotNull(inForce.UsesLocalRules);                   // the setting itself is usually "not configured", which would never name a rule: what is in force says yes or no
        Assert.Equal(WindowsPcState.Way.There, WindowsPcState.Route(System.Net.IPAddress.Loopback));
        if (new WindowsServiceQuery().Status("wscsvc") is { State: 4 }) { Assert.NotNull(WindowsPcState.AnotherFirewallIsOn()); }   // Windows Server has no Security Center
        PcState calm = WindowsPcState.Read(failing: false);
        Assert.False(calm.Offline);                               // looked for only while sharing is failing
        Assert.Equal(default, calm.Blocked);
        Assert.True(Enum.IsDefined(WindowsPcState.Proxy()));
        PcState failing = WindowsPcState.Read(failing: true);
        Assert.Equal(calm.Firewall, failing.Firewall);            // the reason is looked for besides
        Assert.True(!failing.Offline || failing.Blocked == default);   // no rule is looked for on a PC with no network
    }

    // ---- what is said ----

    private static SnowflakeSummary Say(SnowflakeReading reading, PcState pc, bool canApprove = true) => PcNotices.Apply(SnowflakeSummary.Of(reading, T0), reading, sharing: true, pc, canApprove);

    [Fact]
    public void NothingKnownChangesNothing()
    {
        foreach (SnowflakeReading r in new[] { Reading(), Reading(people: 2), Reading(broker: false), Reading(unopened: 9), Reading(state: ProxyState.PausedByUser) })
        {
            SnowflakeSummary plain = SnowflakeSummary.Of(r, T0);
            Assert.Equal(plain, Say(r, PcState.None));
            Assert.Same(plain, PcNotices.Apply(plain, r, sharing: false, new PcState { Offline = true, Firewall = FirewallOff.Off, Blocked = new("A rule", "A rule") }, true));
        }
    }

    [Fact]
    public void AFirewallThatIsOffIsSaidBesideTheState()
    {
        PcState off = new() { Firewall = FirewallOff.Off }, another = new() { Firewall = FirewallOff.AnotherIsOn };
        foreach (SnowflakeReading r in new[] { Reading(), Reading(people: 2), Reading(broker: false), Reading(unopened: 9) })
        {
            SnowflakeSummary plain = SnowflakeSummary.Of(r, T0), said = Say(r, off);
            Assert.Equal((plain.Level, plain.Headline, plain.Line), (said.Level, said.Headline, said.Line));   // sharing itself is as well as it was
            Assert.Equal(new PcNotice("Windows Firewall is off.", NoticeAction.FirewallSettings), said.Notice);
            bool failing = PcNotices.Failing(r) != FailingTraffic.None;
            Assert.Equal(failing ? plain.More + "\r\n\r\n" + PcNotices.FirewallOffMore : PcNotices.FirewallOffMore + "\r\n\r\n" + plain.More, said.More);   // what is wrong comes first
            SnowflakeSummary standard = Say(r, off, canApprove: false);   // turning it on needs an administrator: no button, and who can
            Assert.Equal(new PcNotice("Windows Firewall is off.", NoticeAction.None), standard.Notice);
            Assert.Contains(PcNotices.FirewallOffMore + " " + SnowflakeSummary.AskAnAdministrator, standard.More, StringComparison.Ordinal);
            Assert.DoesNotContain(SnowflakeSummary.AskAnAdministrator, said.More, StringComparison.Ordinal);
            foreach (FirewallOff nothingToDo in new[] { FirewallOff.AnotherIsOn, FirewallOff.OffAndNoMoreKnown })
            {
                Assert.DoesNotContain(SnowflakeSummary.AskAnAdministrator, Say(r, new() { Firewall = nothingToDo }, canApprove: false).More, StringComparison.Ordinal);   // it may be meant to be so
            }
            Assert.Equal(new PcNotice("Windows Firewall is off.", NoticeAction.None), Say(r, new() { Firewall = FirewallOff.OffAndNoMoreKnown }).Notice);   // it may be another firewall that is meant to be on
            SnowflakeSummary calm = Say(r, another);
            Assert.Equal(new PcNotice("Windows Firewall is off.", NoticeAction.None), calm.Notice);   // on purpose, and Windows' page has nothing to turn on
            Assert.Contains("Another firewall is on. Puddle Jumper's home network rule needs Windows Firewall.", calm.More, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void OfflineIsSaidOnlyWhileTheServersDoNotAnswerAndNobodyIsConnected()
    {
        PcState offline = new() { Offline = true };
        foreach (SnowflakeReading r in new[] { Reading(broker: false), Reading(bridge: false) })
        {
            foreach (bool admin in new[] { true, false })
            {
                SnowflakeSummary said = Say(r, offline, admin);
                Assert.Equal((SummaryLevel.Warning, "This PC is offline", "Sharing continues when the internet is back.", string.Empty), (said.Level, said.Headline, said.Line, said.More));
                Assert.Equal((NoticeAction.NetworkSettings, null), (said.Fix, said.Notice));
            }
        }
        foreach (SnowflakeReading r in new[] { Reading(), Reading(people: 1, broker: false), Reading(unopened: 9) }) { Assert.Equal(SnowflakeSummary.Of(r, T0), Say(r, offline)); }
    }

    [Fact]
    public void ABlockIsSaidOnlyForTheTrafficThatIsFailing()
    {
        PcState tcp = new() { Blocked = new("Keep it in", null) }, udp = new() { Blocked = new(null, "Keep it in") };
        foreach ((SnowflakeReading r, PcState pc) in new[] { (Reading(broker: false), tcp), (Reading(unopened: 6), udp) })
        {
            SnowflakeSummary said = Say(r, pc);
            Assert.Equal(("Blocked by Windows Firewall", "New people cannot connect just now."), (said.Headline, said.Line));
            Assert.Equal("The rule \u201CKeep it in\u201D stops sgc-snowflake.exe, Puddle Jumper's sharing program. It is in Advanced settings, under Outbound Rules.", said.More);
            Assert.Equal((NoticeAction.FirewallRules, null), (said.Fix, said.Notice));
            SnowflakeSummary other = Say(r, pc, canApprove: false);
            Assert.Equal((said.Headline, NoticeAction.None, null), (other.Headline, other.Fix, other.Notice));   // still something to put right, by somebody else
            Assert.Equal(said.More + " " + SnowflakeSummary.AskAnAdministrator, other.More);
        }
        foreach ((SnowflakeReading r, PcState pc) in new[] { (Reading(broker: false), udp), (Reading(unopened: 6), tcp), (Reading(unopened: 5), udp), (Reading(), tcp), (Reading(people: 1, broker: false), tcp) })
        {
            Assert.Equal(SnowflakeSummary.Of(r, T0), Say(r, pc));
        }
        SnowflakeReading name = Reading() with { BrokerNameBlocked = true };
        Assert.Equal(("Blocked by Windows Firewall", "Sharing is blocked here"), (Say(name, tcp).Headline, Say(name, udp).Headline));   // a rule that is known is the one to act on
        Assert.Equal("This PC is offline", Say(Reading(broker: false), tcp with { Offline = true }).Headline);   // first: no rule matters without a network
    }

    [Fact]
    public void TheWordsAreShort()
    {
        static int Words(string s) => s.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Length;
        Assert.True(Words(PcNotices.OfflineHeadline) <= 5 && Words(PcNotices.BlockedHeadline) <= 5);
        Assert.True(Words(PcNotices.OfflineLine) <= 8);
        Assert.Equal((4, 14, 12, 16), (Words(PcNotices.FirewallOffText), Words(PcNotices.FirewallOffMore), Words(PcNotices.AnotherFirewallMore), Words(PcNotices.BlockedMore(string.Empty))));
        Assert.StartsWith("A rule stops sgc-snowflake.exe", PcNotices.BlockedMore(" \r\n"), StringComparison.Ordinal);   // a rule can have no name
        string wide = PcNotices.BlockedMore(new string('x', 500) + "\u0007");
        Assert.StartsWith("The rule \u201C" + new string('x', 60) + "\u2026\u201D stops", wide, StringComparison.Ordinal);
    }

    // ---- when it looks ----

    private static async Task<PcState> Ended(PcWatch watch, bool failing, DateTimeOffset now)
    {
        if (watch.Looking is { } look) { try { await look; } catch (InvalidOperationException) { } }
        return watch.Look(failing, now);
    }

    [Fact]
    public async Task ALookIsNeverWaitedForAndItsAnswerIsUsedNext()
    {
        List<bool> asked = [];
        PcWatch watch = new(failing => { lock (asked) { asked.Add(failing); } return new PcState { Offline = failing }; });
        Assert.Same(PcState.None, watch.Look(true, T0));
        Assert.True((await Ended(watch, true, T0.AddSeconds(5))).Offline);
        Assert.True(watch.Look(true, T0.AddSeconds(29)).Offline);
        Assert.Equal([true], asked);
        _ = watch.Look(false, T0.AddSeconds(30));
        Assert.False((await Ended(watch, false, T0.AddSeconds(35))).Offline);
        Assert.Equal([true, false], asked);
        watch.Soon(T0.AddSeconds(36));                               // the person went to change a setting
        _ = watch.Look(false, T0.AddSeconds(40));
        _ = await Ended(watch, false, T0.AddSeconds(41));
        _ = watch.Look(false, T0.AddSeconds(45));
        _ = await Ended(watch, false, T0.AddSeconds(46));
        Assert.Equal(4, asked.Count);
        _ = watch.Look(false, T0.AddSeconds(160));                   // two minutes on, at the usual pace again
        _ = await Ended(watch, false, T0.AddSeconds(165));
        _ = watch.Look(false, T0.AddSeconds(170));
        Assert.Equal(5, asked.Count);
    }

    [Fact]
    public async Task AnOldAFailedOrALostAnswerSaysNothing()
    {
        int n = 0;
        PcWatch watch = new(_ => ++n == 2 ? throw new InvalidOperationException("no") : new PcState { Offline = true });
        _ = watch.Look(true, T0);
        Assert.True((await Ended(watch, true, T0.AddSeconds(5))).Offline);
        Assert.Same(PcState.None, watch.Look(true, T0.AddMinutes(10)));          // sharing was off meanwhile, or the PC slept
        Assert.Same(PcState.None, await Ended(watch, true, T0.AddMinutes(10).AddSeconds(5)));   // and that look failed
        _ = watch.Look(true, T0.AddMinutes(11));
        Assert.True((await Ended(watch, true, T0.AddMinutes(11).AddSeconds(5))).Offline);
        Assert.Same(PcState.None, watch.Look(true, T0));                         // the clock was set back

        using ManualResetEventSlim never = new();
        PcWatch stuck = new(_ => { never.Wait(); return new PcState { Offline = true }; });
        for (int s = 0; s <= 600; s += 5) { Assert.Same(PcState.None, stuck.Look(true, T0.AddSeconds(s))); }
        Task one = stuck.Looking!;
        _ = stuck.Look(true, T0.AddSeconds(605));
        Assert.Same(one, stuck.Looking);                                         // one look at a time, however long it takes
        never.Set();
        await one;
    }

    // ---- through the status the window and the tray share ----

    [Fact]
    public async Task TheStatusSaysItWhileSharingIsOnAndOnlyThen()
    {
        PcWatch watch = new(_ => new PcState { Firewall = FirewallOff.Off });
        ProxyStatus status = new() { Pc = watch };
        Assert.Null(status.Observe(Reading(), T0)!.Summary.Notice);
        await watch.Looking!;
        Assert.Equal(PcNotices.FirewallOffText, status.Observe(Reading(), T0.AddSeconds(5))!.Summary.Notice!.Text);
        foreach (ProxyState off in new[] { ProxyState.PausedByUser, ProxyState.PausedOnBattery, ProxyState.PausedByCap, ProxyState.Starting, ProxyState.Error, ProxyState.Off })
        {
            Assert.Null(status.Observe(Reading(state: off), T0.AddSeconds(6))!.Summary.Notice);
        }
        // an account that sees no numbers: Windows says the service is on
        status = new() { Pc = watch };
        status.NoteDetails(ServiceDetails.None with { Closed = true });
        status.NoteStopped(false);
        SnowflakeSummary closed = status.Observe(null, T0.AddSeconds(10))!.Summary;
        Assert.Equal("Switched on", closed.Headline);
        Assert.Equal(PcNotices.FirewallOffText, closed.Notice!.Text);
    }
}
