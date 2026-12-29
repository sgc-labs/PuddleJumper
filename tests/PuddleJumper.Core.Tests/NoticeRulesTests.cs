// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What the main window says beside its ordinary state: the fix and the notice, each one's words and buttons, and the one shown when more than one is true.</summary>
public sealed class NoticeRulesTests
{
    private const string FirewallText = "Windows Firewall is off.", OfferText = "An offer.", UpdatedText = "Updated to 0.9.3.", NoNewPeople = "New people cannot connect just now.";
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static readonly ReleaseVersion Running = Version("0.9.3");
    private static readonly PcState OfflinePc = new() { Offline = true }, RulePc = new() { Blocked = new("A rule", "A rule") }, WallPc = new() { Firewall = FirewallOff.Off };
    private static readonly StripNotice Found = NoticeRules.Update(new(OfferText, new("First", "it", "What it does."), new("Second", "it")) { CanWait = true })!;

    private static readonly NoticeButton FirewallButton = new("Open firewall settings", string.Empty, "Opens Windows Security, where you can turn on Windows Firewall.", NoticeAction.FirewallSettings);
    private static readonly NoticeButton RuleButton = new("Open firewall settings", string.Empty, "Opens Windows Security. The rule is in Advanced settings.", NoticeAction.FirewallRules);
    private static readonly NoticeButton NetworkButton = new("Open network settings", string.Empty, "Opens Windows Settings.", NoticeAction.NetworkSettings);
    private static readonly NoticeButton SecurityButton = new("Open Windows Security", string.Empty, string.Empty, NoticeAction.WindowsSecurity);

    private static ReleaseVersion Version(string text) => ReleaseVersion.TryParse(text, out ReleaseVersion? version) ? version! : throw new ArgumentException(text);

    /// <summary>The state as the window has it, sharing on.</summary>
    private static SnowflakeSummary State(PcState? pc = null, bool canApprove = true, bool broker = true, long unopened = 0, bool name = false, long people = 0)
    {
        SnowflakeReading reading = new() { State = ProxyState.Running, ClientsNow = people, NatType = "open", BrokerOk = broker, BridgeOk = true, UnopenedInARow = unopened, BrokerNameBlocked = name };
        return PcNotices.Apply(SnowflakeSummary.Of(reading, T0), reading, sharing: true, pc ?? PcState.None, canApprove);
    }

    /// <summary>
    /// An update that cannot wait: one with a link to press, one that is counted and one with nothing to press. The library's own words at each step go through the same
    /// conversion in <c>UpdateStepsTests</c>, beside the update they come from.
    /// </summary>
    private static StripNotice[] Steps() =>
    [
        NoticeRules.Update(new("A step to press.", new("First", "it"), new("Second", "it")))!,
        NoticeRules.Update(new("A step at 40%", null, new("Second", "it")) { News = "A step", Progress = 0.4 })!,
        NoticeRules.Update(new("A step."))!,
    ];

    /// <summary>The two ways a new version is offered: the app can update itself, or only the page can be opened.</summary>
    private static StripNotice[] Offers() => [Found, NoticeRules.Update(new("The other offer.", new("First", "it")) { CanWait = true })!];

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
        StripNotice updated = NoticeRules.Updated(Running, added: true), wall = NoticeRules.Pick(StateOf("firewall off"), null, null).Notice!, bare = NoticeRules.Pick(StateOf("firewall off, nothing to press"), null, null).Notice!;
        Assert.Equal((UpdatedText, true), (updated.Text, updated.CanWait));
        Assert.Equal(new NoticeButton("What's new", "version 0.9.3", string.Empty, NoticeAction.WhatsNew), updated.First);
        Assert.Equal(new NoticeButton("Hide", "version 0.9.3", string.Empty, NoticeAction.Hide), updated.Second);
        Assert.Equal(updated with { First = null }, NoticeRules.Updated(Running, added: false));   // nothing to read about: only the way out
        Assert.Equal((FirewallText, FirewallButton, null), (wall.Text, wall.First, wall.Second));   // it stays for as long as it is true
        Assert.Equal((FirewallText, null, null), (bare.Text, bare.First, bare.Second));
        StripNotice earlier = NoticeRules.EarlierProgram;
        Assert.Equal(("Sharing is not up to date.", null, true), (earlier.Text, earlier.Second, earlier.CanWait));
        NoticeButton button = new("Update sharing", string.Empty, "Windows asks for your permission.", NoticeAction.UpdateSharing);
        Assert.Equal(button, earlier.First);
    }

    /// <summary>An update says the library's words, with nothing of them changed or left out; its two links are told apart by what they do.</summary>
    [Fact]
    public void AnUpdateKeepsTheLibrarysWords()
    {
        Assert.Null(NoticeRules.Update(null));
        Assert.Equal((OfferText, OfferText, true, null), (Found.Text, Found.News, Found.CanWait, Found.Progress));
        Assert.Equal(new NoticeButton("First", "it", "What it does.", NoticeAction.UpdateFirst), Found.First);
        Assert.Equal(new NoticeButton("Second", "it", string.Empty, NoticeAction.UpdateSecond), Found.Second);
        StripNotice counted = Steps()[1], bare = Steps()[2];
        Assert.Equal(("A step at 40%", "A step", 0.4, false, null), (counted.Text, counted.News, counted.Progress, counted.CanWait, counted.First));
        Assert.Equal((null, null), (bare.First, bare.Second));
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
            Assert.Equal(fix, NoticeRules.Pick(StateOf(state), null, null).Fix);
        }
        Assert.Equal(NetworkButton, NoticeRules.Pick(State(OfflinePc, canApprove: false, broker: false), null, null).Fix!.Button);   // every account can open it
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
        foreach (StripNotice? note in new[] { null, NoticeRules.Updated(Running, added: true), NoticeRules.Updated(Running, added: false) })
        {
            string? without = note is null ? alone : updated;
            WindowNotices plain = NoticeRules.Pick(summary, null, note);
            Assert.Equal((fix, without, string.Empty), (plain.Fix is not null, plain.Notice?.Text, plain.Waiting));
            string? shown = NoticeRules.Pick(summary, null, note, earlierProgram: true).Notice?.Text;
            Assert.Equal(offerShown ? NoticeRules.EarlierProgram.Text : alone, shown);
            foreach (StripNotice offer in Offers())
            {
                Assert.Equal(NoticeRules.Pick(summary, offer, note), NoticeRules.Pick(summary, offer, note, earlierProgram: true));
                WindowNotices said = NoticeRules.Pick(summary, offer, note);
                Assert.Equal(plain.Fix, said.Fix);
                Assert.Equal(offerShown ? offer.Text : alone, said.Notice?.Text);
                Assert.Equal(offerShown ? string.Empty : offer.Text, said.Waiting);   // Learn more then names it
            }
            foreach (StripNotice step in Steps())
            {
                WindowNotices said = NoticeRules.Pick(summary, step, note);
                Assert.Equal((plain.Fix, step, string.Empty), (said.Fix, said.Notice, said.Waiting));
            }
        }
    }
}
