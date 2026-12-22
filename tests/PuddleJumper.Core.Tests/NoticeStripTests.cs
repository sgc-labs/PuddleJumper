// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What the main window says beside its ordinary state: the fix and the notice, each one's words and buttons, and the one shown when more than one is true.</summary>
public sealed class NoticeStripTests
{
    private const string FirewallText = "Windows Firewall is off.", NewText = "Puddle Jumper 1.0.0 is out.", UpdatedText = "Updated to 0.9.3.", NoNewPeople = "New people cannot connect just now.";
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static readonly ReleaseVersion New = Version("1.0.0"), Running = Version("0.9.3");
    private static readonly PcState OfflinePc = new() { Offline = true }, RulePc = new() { Blocked = new("A rule", "A rule") }, WallPc = new() { Firewall = FirewallOff.Off };
    private static readonly StripNotice Found = NoticeStrip.NewVersion(New);

    private static readonly NoticeButton FirewallButton = new("Open firewall settings", string.Empty, "Opens Windows Security, where you can turn on Windows Firewall.", NoticeAction.FirewallSettings);
    private static readonly NoticeButton RuleButton = new("Open firewall settings", string.Empty, "Opens Windows Security. The rule is in Advanced settings.", NoticeAction.FirewallRules);
    private static readonly NoticeButton NetworkButton = new("Open network settings", string.Empty, string.Empty, NoticeAction.NetworkSettings);
    private static readonly NoticeButton SecurityButton = new("Open Windows Security", string.Empty, string.Empty, NoticeAction.WindowsSecurity);

    private static ReleaseVersion Version(string text) => ReleaseVersion.TryParse(text, out ReleaseVersion? version) ? version! : throw new ArgumentException(text);

    /// <summary>The state as the window has it, sharing on.</summary>
    private static SnowflakeSummary State(PcState? pc = null, bool canApprove = true, bool broker = true, long unopened = 0, bool name = false, long people = 0)
    {
        SnowflakeReading reading = new() { State = ProxyState.Running, ClientsNow = people, NatType = "open", BrokerOk = broker, BridgeOk = true, UnopenedInARow = unopened, BrokerNameBlocked = name };
        return PcNotices.Apply(SnowflakeSummary.Of(reading, T0), reading, sharing: true, pc ?? PcState.None, canApprove);
    }

    /// <summary>The steps of an update the person started, as the library's update model says them.</summary>
    private static StripNotice[] Steps()
    {
        NoticeButton First(string label) => new(label, "version 1.0.0", string.Empty, NoticeAction.UpdateFirst);
        NoticeButton later = new("Later", "version 1.0.0", string.Empty, NoticeAction.UpdateSecond), cancel = new("Cancel", "the download", string.Empty, NoticeAction.UpdateSecond);
        return
        [
            new("Downloading version 1.0.0… 40%", null, cancel) { News = "Downloading version 1.0.0…", Progress = 0.4 },
            new("Version 1.0.0 is ready to install.", First("Install"), later),
            new("Opening setup…"),
            new("The setup window is open."),
            new("The download stopped.", First("Try again"), later),
            new("Update not installed. It failed a check.", First("Try again"), later),
            new("Not enough space on this PC.", First("Try again"), later),
            new("The update did not start.", First("Download page"), later),
        ];
    }

    /// <summary>The two ways a new version is offered: the app can update itself, or only the page can be opened.</summary>
    private static StripNotice[] Offers() =>
    [
        new("Version 1.0.0 is out (59 MB).", new("Update", "version 1.0.0", string.Empty, NoticeAction.UpdateFirst), new("Later", "version 1.0.0", string.Empty, NoticeAction.UpdateSecond)) { CanWait = true },
        Found,
    ];

    private static SnowflakeSummary StateOf(string name) => name switch
    {
        "sharing" => State(),
        "helping" => State(people: 3),
        "stopped" => SnowflakeSummary.Stopped(null),
        "no answer" => State(broker: false),
        "failing" => State(unopened: 6),
        "another account" => SnowflakeSummary.SharingWithoutNumbers,
        "firewall off" => State(WallPc),
        "firewall off, helping" => State(WallPc, people: 3),
        "firewall off, no answer" => State(WallPc, broker: false),
        "firewall off, nothing to press" => State(WallPc, canApprove: false),
        "offline" => State(OfflinePc, broker: false),
        "offline, firewall off" => State(OfflinePc with { Firewall = FirewallOff.Off }, broker: false),
        "rule" => State(RulePc, broker: false),
        "rule, visitors" => State(RulePc, unopened: 6),
        "rule, nothing to press" => State(RulePc, canApprove: false, broker: false),
        "rule, firewall off" => State(RulePc with { Firewall = FirewallOff.Off }, broker: false),
        "rule, name" => State(RulePc, name: true),
        "name" => State(name: true),
        "name, firewall off" => State(WallPc, name: true),
        "name, firewall off, nothing to press" => State(WallPc, canApprove: false, name: true),
        "antivirus" => SnowflakeSummary.ProgramBlocked,
        "looking" => SnowflakeSummary.Looking,
        "problem" => SnowflakeSummary.NotStaying,
        _ => throw new ArgumentException(name),
    };

    // ---- the words ----

    [Fact]
    public void EachNoticeHasItsWordsAndButtons()
    {
        StripNotice updated = NoticeStrip.Updated(Running), wall = NoticeStrip.Pick(StateOf("firewall off"), null, null).Notice!, bare = NoticeStrip.Pick(StateOf("firewall off, nothing to press"), null, null).Notice!;
        Assert.Equal((NewText, NewText, true, null), (Found.Text, Found.News, Found.CanWait, Found.Progress));
        Assert.Equal(new NoticeButton("Download page", "version 1.0.0", "Opens the download page in your browser.", NoticeAction.DownloadPage), Found.First);
        Assert.Equal(new NoticeButton("Later", "version 1.0.0", string.Empty, NoticeAction.Later), Found.Second);
        Assert.Equal((UpdatedText, true), (updated.Text, updated.CanWait));
        Assert.Equal(new NoticeButton("What's new", "version 0.9.3", string.Empty, NoticeAction.WhatsNew), updated.First);
        Assert.Equal(new NoticeButton("Hide", "version 0.9.3", string.Empty, NoticeAction.Hide), updated.Second);
        Assert.Equal((FirewallText, FirewallButton, null), (wall.Text, wall.First, wall.Second));   // it stays for as long as it is true
        Assert.Equal((FirewallText, null, null), (bare.Text, bare.First, bare.Second));
    }

    /// <summary>The four states that can be put right on this PC, and the button where this account can.</summary>
    [Fact]
    public void EachFixHasItsWordsAndButton()
    {
        foreach ((string state, StateFix fix) in new (string, StateFix)[]
        {
            ("offline", new("This PC is offline", "Sharing continues when the internet is back.", NetworkButton)),
            ("offline, firewall off", new("This PC is offline", "Sharing continues when the internet is back.", NetworkButton)),
            ("rule", new("Blocked by Windows Firewall", NoNewPeople, RuleButton)),
            ("rule, visitors", new("Blocked by Windows Firewall", NoNewPeople, RuleButton)),
            ("rule, name", new("Blocked by Windows Firewall", NoNewPeople, RuleButton)),   // a rule that is known is the one to act on
            ("rule, nothing to press", new("Blocked by Windows Firewall", NoNewPeople, null)),
            ("name", new("Sharing is blocked here", NoNewPeople, null)),
            ("name, firewall off", new("Sharing is blocked here", NoNewPeople, null)),
            ("antivirus", new("Blocked by your antivirus", SnowflakeSummary.ProgramBlocked.Line, SecurityButton)),
        })
        {
            Assert.Equal(fix, NoticeStrip.Pick(StateOf(state), null, null).Fix);
        }
        Assert.Equal(NetworkButton, NoticeStrip.Pick(State(OfflinePc, canApprove: false, broker: false), null, null).Fix!.Button);   // every account can open it
    }

    // ---- which one ----

    /// <summary>
    /// Every state with every other fact that can be true with it. What is expected with neither an update nor a note, with the note after an update alone, and with an offer;
    /// an update the person started comes first in each.
    /// </summary>
    [Theory]
    [InlineData("sharing", false, null, UpdatedText, true)]
    [InlineData("helping", false, null, UpdatedText, true)]
    [InlineData("stopped", false, null, UpdatedText, true)]
    [InlineData("no answer", false, null, UpdatedText, true)]
    [InlineData("failing", false, null, UpdatedText, true)]
    [InlineData("another account", false, null, UpdatedText, true)]
    [InlineData("firewall off", false, FirewallText, FirewallText, false)]
    [InlineData("firewall off, helping", false, FirewallText, FirewallText, false)]
    [InlineData("firewall off, no answer", false, FirewallText, FirewallText, false)]
    [InlineData("firewall off, nothing to press", false, FirewallText, UpdatedText, true)]
    [InlineData("offline", true, null, null, false)]
    [InlineData("offline, firewall off", true, null, null, false)]
    [InlineData("rule", true, null, null, false)]
    [InlineData("rule, visitors", true, null, null, false)]
    [InlineData("rule, nothing to press", true, null, null, false)]
    [InlineData("rule, firewall off", true, null, null, false)]
    [InlineData("rule, name", true, null, null, false)]
    [InlineData("name", true, null, null, false)]
    [InlineData("name, firewall off", true, null, null, false)]
    [InlineData("name, firewall off, nothing to press", true, null, null, false)]
    [InlineData("antivirus", true, null, null, false)]
    [InlineData("looking", false, null, null, false)]
    [InlineData("problem", false, null, null, false)]
    public void OneFixAndOneNoticeAtMostInTheOrderThatIsFixed(string state, bool fix, string? alone, string? updated, bool offerShown)
    {
        SnowflakeSummary summary = StateOf(state);
        foreach (ReleaseVersion? note in new[] { null, Running })
        {
            string? without = note is null ? alone : updated;
            WindowNotices plain = NoticeStrip.Pick(summary, null, note);
            Assert.Equal((fix, without, string.Empty), (plain.Fix is not null, plain.Notice?.Text, plain.Waiting));
            foreach (StripNotice offer in Offers())
            {
                WindowNotices said = NoticeStrip.Pick(summary, offer, note);
                Assert.Equal(plain.Fix, said.Fix);
                Assert.Equal(offerShown ? offer.Text : alone, said.Notice?.Text);
                Assert.Equal(offerShown ? string.Empty : offer.Text, said.Waiting);   // Learn more then names it
            }
            foreach (StripNotice step in Steps())
            {
                WindowNotices said = NoticeStrip.Pick(summary, step, note);
                Assert.Equal((plain.Fix, step, string.Empty), (said.Fix, said.Notice, said.Waiting));
            }
        }
    }
}
