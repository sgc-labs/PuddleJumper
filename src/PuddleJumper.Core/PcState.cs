// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>Whether Windows Firewall is off, for the home network rule, which only it applies.</summary>
public enum FirewallOff
{
    /// <summary>It is on, or it is not known for certain that it is off.</summary>
    No,

    /// <summary>It is off for every network this PC is on now, and no other maker's firewall is on.</summary>
    Off,

    /// <summary>It is off, and another maker's firewall says it is on (Windows Security Center).</summary>
    AnotherIsOn,

    /// <summary>It is off, and Windows does not say whether another firewall is on.</summary>
    OffAndNoMoreKnown,
}

/// <summary>The kind of traffic that is failing.</summary>
public enum FailingTraffic
{
    None,

    /// <summary>A Tor Project server does not answer.</summary>
    Tcp,

    /// <summary>Nobody sent here can connect.</summary>
    Udp,
}

/// <summary>The Windows Firewall rules that stop the sharing program sending, wherever it goes: the name of the first for each kind of traffic, or null where none does.</summary>
public readonly record struct FirewallBlock(string? Tcp, string? Udp);

/// <summary>
/// What Windows says about this PC that bears on sharing. Each is set only when it is certain; anything not told, or not told for sure, is left out.
/// </summary>
public sealed record PcState
{
    /// <summary>Nothing is known, so nothing is said.</summary>
    public static PcState None { get; } = new();

    /// <summary>No network leads anywhere outside this PC's own, over IPv4 or IPv6 (<see cref="WindowsPcState.IsOffline"/>).</summary>
    public bool Offline { get; init; }

    /// <summary>Whether Windows Firewall is off.</summary>
    public FirewallOff Firewall { get; init; }

    /// <summary>The rules that stop the sharing program. Looked for only while sharing is failing.</summary>
    public FirewallBlock Blocked { get; init; }
}

/// <summary>What the one button of a <see cref="PcNotice"/> opens.</summary>
public enum PcNoticeAction
{
    /// <summary>No button: there is nothing this account can do there.</summary>
    None,

    /// <summary>Windows Security's firewall page, to turn the firewall on.</summary>
    FirewallSettings,

    /// <summary>The same page, to change a rule.</summary>
    FirewallRules,

    /// <summary>The network page of Windows' Settings.</summary>
    NetworkSettings,
}

/// <summary>A notice about this PC, shown in the window's footer in the place of the time.</summary>
/// <param name="Text">The words, or empty where the headline says it.</param>
/// <param name="Action">What its one button opens.</param>
public sealed record PcNotice(string Text, PcNoticeAction Action);

/// <summary>Puts what is known of the PC (<see cref="PcState"/>) into what the window and the tray say.</summary>
public static class PcNotices
{
    /// <summary>The headline when there is no network to share over.</summary>
    public const string OfflineHeadline = "This PC is offline";

    /// <summary>Its line. The sharing program keeps trying by itself.</summary>
    public const string OfflineLine = "Sharing continues when the internet is back.";

    /// <summary>The headline when a Windows Firewall rule stops the sharing program and nobody can connect.</summary>
    public const string BlockedHeadline = "Blocked by Windows Firewall";

    /// <summary>Learn more under <see cref="BlockedHeadline"/>: what does it, and where it is on the page the button opens.</summary>
    internal static string BlockedMore(string rule)
    {
        string name = new([.. rule.Where(c => !char.IsControl(c))]);   // the words are another program's or a person's
        name = name.Length > MostOfAName ? name[..MostOfAName].TrimEnd() + "\u2026" : name.Trim();
        return (name.Length == 0 ? "A rule" : "The rule \u201C" + name + "\u201D") + " stops " + SnowflakeLayout.ExeName + ", Puddle Jumper's sharing program. It is in Advanced settings, under Outbound Rules.";
    }

    private const int MostOfAName = 60;

    /// <summary>The notice while Windows Firewall is off.</summary>
    public const string FirewallOffText = "Windows Firewall is off.";

    /// <summary>Learn more for <see cref="FirewallOffText"/>.</summary>
    public const string FirewallOffMore = "Puddle Jumper uses it to keep the people you help off your home network.";

    /// <summary>The same where another maker's firewall is on: nothing is wrong, and there is nothing to turn on.</summary>
    public const string AnotherFirewallMore = "Another firewall is on. Puddle Jumper's home network rule needs Windows Firewall.";

    /// <summary>The summary with what is known of the PC in it, while sharing is on; any other is returned unchanged.</summary>
    /// <param name="summary">What the proxy's own state comes to.</param>
    /// <param name="reading">The reading it is of, or null where this account sees no numbers.</param>
    /// <param name="sharing">Sharing is on, as far as anyone can tell.</param>
    /// <param name="pc">What Windows says about this PC.</param>
    /// <param name="canApprove">Whether this account can change the firewall: one that cannot is given no button for it.</param>
    public static SnowflakeSummary Apply(SnowflakeSummary summary, SnowflakeReading? reading, bool sharing, PcState pc, bool canApprove)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(pc);
        if (!sharing) { return summary; }
        FailingTraffic failing = Failing(reading);
        if (pc.Offline && failing == FailingTraffic.Tcp)
        {
            return summary with { Headline = OfflineHeadline, Line = OfflineLine, More = string.Empty, Notice = new(string.Empty, PcNoticeAction.NetworkSettings) };
        }
        if (failing switch { FailingTraffic.Tcp => pc.Blocked.Tcp, FailingTraffic.Udp => pc.Blocked.Udp, _ => null } is { } rule)
        {
            return summary with { Headline = BlockedHeadline, Line = SnowflakeSummary.NoNewPeople, More = BlockedMore(rule), Notice = canApprove ? new(string.Empty, PcNoticeAction.FirewallRules) : null };
        }
        return pc.Firewall switch
        {
            FirewallOff.Off => Off(FirewallOffMore, canApprove ? PcNoticeAction.FirewallSettings : PcNoticeAction.None),
            FirewallOff.OffAndNoMoreKnown => Off(FirewallOffMore, PcNoticeAction.None),
            FirewallOff.AnotherIsOn => Off(AnotherFirewallMore, PcNoticeAction.None),
            _ => summary,
        };

        SnowflakeSummary Off(string more, PcNoticeAction action) => summary with
        {
            More = summary.More.Length == 0 ? more : failing == FailingTraffic.None ? more + "\r\n\r\n" + summary.More : summary.More + "\r\n\r\n" + more,   // what is wrong comes first
            Notice = new(FirewallOffText, action),
        };
    }

    /// <summary>
    /// The kind of traffic that is failing while nobody is connected: TCP when a Tor Project server does not answer, UDP when nobody sent here can connect.
    /// None while anyone is connected, whatever else fails: the PC is online and the program is not stopped.
    /// </summary>
    public static FailingTraffic Failing(SnowflakeReading? reading) =>
        reading is not { State: ProxyState.Running, ClientsNow: <= 0 } ? FailingTraffic.None
        : reading.BrokerOk == false || reading.BridgeOk == false || reading.BrokerNameBlocked ? FailingTraffic.Tcp
        : reading.UnopenedInARow >= SnowflakeSummary.UnreachableAfter ? FailingTraffic.Udp
        : FailingTraffic.None;
}

/// <summary>
/// Looks at the PC now and then while sharing is on, away from the window's thread, and keeps the last answer. A look is never waited for: its answer is used at the
/// next reading, and one that does not come back is given up. Used from the UI thread.
/// </summary>
/// <param name="read">Reads the PC; told whether sharing is failing, when it looks for the reason too.</param>
public sealed class PcWatch(Func<bool, PcState> read)
{
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(30), EverySoon = TimeSpan.FromSeconds(4), SoonFor = TimeSpan.FromMinutes(2), Kept = TimeSpan.FromMinutes(2);

    private Task<PcState>? _look;
    private DateTimeOffset _at = DateTimeOffset.MinValue, _soonUntil = DateTimeOffset.MinValue;

    /// <summary>What the last look came to, or <see cref="PcState.None"/>.</summary>
    public PcState Now { get; private set; } = PcState.None;

    /// <summary>The look under way, or null; a test waits for it.</summary>
    public Task? Looking => _look;

    /// <summary>Takes the answer of a look that has ended, and starts the next one when it is due.</summary>
    public PcState Look(bool failing, DateTimeOffset now)
    {
        bool stale = now < _at || now - _at > Kept;   // sharing was off, the PC slept, the clock was set back, or a look does not come back
        if (_look is { IsCompleted: true } done)
        {
            Now = done.IsCompletedSuccessfully && !stale ? done.Result : PcState.None;
            _look = null;
        }
        else if (stale) { Now = PcState.None; }
        if (_look is null && (stale || now - _at >= (now < _soonUntil ? EverySoon : Every)))
        {
            _at = now;
            _look = Task.Run(() => read(failing));
        }
        return Now;
    }

    /// <summary>Looks more often for a while: the person has gone to change a setting.</summary>
    public void Soon(DateTimeOffset now)
    {
        _soonUntil = now + SoonFor;
    }
}
