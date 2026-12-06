// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>A Windows service that runs tor.exe: its name, the torrc it was told to use, the torrc's text (null when there is none or it could not be read in full) and the path of its tor.exe.</summary>
/// <param name="Name">The service's name.</param>
/// <param name="Torrc">The torrc's path from the service's command line, or empty.</param>
/// <param name="Text">What the torrc says, or null.</param>
/// <param name="Exe">The full path of its tor.exe from the service's command line, or empty when that could not be told.</param>
public sealed record TorService(string Name, string Torrc, string? Text, string Exe = "");

/// <summary>
/// What a person's yes to a warning about Tor on this PC covers, as the app passes it on to the setup (sgc-labs/PuddleJumper#2): a yes to the bridge warning covers any Tor, a yes to Tor whose settings
/// could not be read or fully checked covers only that, and a yes to "cannot tell whether Tor is here" covers nothing. A yes to an unknown is never taken as a yes to a known bridge.
/// </summary>
public enum TorYes
{
    /// <summary>No warning about Tor being here was shown, or the person said yes to <see cref="TorOnPc.CouldNotCheckWarning"/>.</summary>
    None,

    /// <summary>A yes to <see cref="TorOnPc.UnreadableWarning"/> or <see cref="TorOnPc.FoundAfterAllWarning"/>: sent to the setup as <c>torNotCheckedAccepted</c>.</summary>
    NotChecked,

    /// <summary>A yes to <see cref="TorOnPc.BridgeWarning"/>: sent to the setup as <c>torWarningAccepted</c>.</summary>
    Bridge,
}

/// <summary>What else is on this PC that a new Snowflake proxy must make room for (read from the real PC; replaced by a fake in tests).</summary>
public interface IPcInventory
{
    /// <summary>Every service that runs tor.exe, stopped ones too (a bridge's address stays its address while it is stopped).</summary>
    IReadOnlyList<TorService> TorServices();

    /// <summary>The names of the services that run an sgc-snowflake.exe.</summary>
    IReadOnlyList<string> SnowflakeServices();

    /// <summary>The status-page ports of the Snowflake proxies on this PC, running or not.</summary>
    IReadOnlyList<int> SnowflakePorts();
}

/// <summary>
/// What a tor service's torrc means for a Snowflake proxy beside it: whether it makes tor a bridge (never run both: every Snowflake
/// client sees this PC's address, which a bridge keeps hidden) and which ports it uses (a proxy's status page must not take one).
/// </summary>
public static partial class TorOnPc
{
    /// <summary>The program and the torrc (<c>-f</c>) from a service's command line; either may be empty.</summary>
    /// <param name="imagePath">The command line exactly as Windows keeps it.</param>
    public static (string Exe, string Torrc) SplitImagePath(string imagePath)
    {
        ArgumentNullException.ThrowIfNull(imagePath);
        Match quoted = QuotedExe().Match(imagePath);
        Match bare = quoted.Success ? quoted : BareExe().Match(imagePath);
        string exe = bare.Success ? bare.Groups[1].Value : string.Empty;
        Match rc = TorrcArg().Match(imagePath);
        string torrc = rc.Success ? (rc.Groups[1].Success ? rc.Groups[1].Value : rc.Groups[2].Value) : string.Empty;
        return (exe, torrc);
    }

    /// <summary>
    /// The plain warning to show before setting up beside these tor services (one is a bridge, or none can be told not to be one), saying why it is better not to; null when there is no
    /// reason to warn. It is a warning, not a stop: the app asks "Do you want to set it up anyway?" after it, and the person may go ahead. "Bridge" is said only to a person who has one
    /// (who set it up and knows the word), and is said in plain words where it is used; the warning for Tor whose settings could not be read or fully checked (no torrc that could be read, or one that includes others) does not use the word at all, since that
    /// person may not know it (sgc-labs/Chappaai#250). Neither says "relay".
    /// </summary>
    public static string? Warning(IEnumerable<TorService> services) => YesNeeded(services) switch
    {
        TorYes.Bridge => BridgeWarning,
        // "Unknown" is also a torrc that was read but includes others, which are not followed: "or fully checked" keeps the sentence true of that too.
        TorYes.NotChecked => UnreadableWarning,
        _ => null,
    };

    /// <summary>
    /// The yes a setup beside these tor services needs, decided from what their torrcs say: <see cref="TorYes.Bridge"/> when one is a bridge (even beside Tor that could not be checked),
    /// <see cref="TorYes.NotChecked"/> when none is but one cannot be told not to be, and <see cref="TorYes.None"/> otherwise. <see cref="Warning"/> and the helper's own check both decide from this,
    /// never from the sentence shown, so a bridge is never taken for Tor that could not be checked (sgc-labs/PuddleJumper#2).
    /// </summary>
    public static TorYes YesNeeded(IEnumerable<TorService> services)
    {
        ArgumentNullException.ThrowIfNull(services);
        List<string> kinds = [.. services.Select(t => BridgeKind(t.Text))];
        if (kinds.Contains("bridge")) { return TorYes.Bridge; }
        return kinds.Contains("unknown") ? TorYes.NotChecked : TorYes.None;
    }

    /// <summary>The warning for Tor set up as a bridge on this PC: shown when the app's own look finds one, and when the helper finds one after all (<c>ElevatedWhy.TorBridgeFound</c>, sgc-labs/PuddleJumper#2).</summary>
    public const string BridgeWarning = "This PC is set up to give people whose internet is censored a private way into Tor (as a bridge), and that works best while this PC's address stays secret. Puddle Jumper shows that address to everyone it helps. We recommend you do not set Puddle Jumper up here.";

    /// <summary>The warning for Tor whose settings could not be read or fully checked: Tor is known to be here.</summary>
    public const string UnreadableWarning = "Tor is set up on this PC, and its settings could not be read or fully checked. If it gives people whose internet is censored a private way into Tor, it works best while this PC's address stays secret, and Puddle Jumper shows that address to everyone it helps. We recommend you do not set Puddle Jumper up here unless you know Tor is not used that way.";

    /// <summary>
    /// The warning for when the app cannot look at this PC's services at all (a refused or failed read), so that it cannot tell whether Tor is here: it does not say Tor is. The person is asked and can go ahead,
    /// instead of being sent round again by the helper's own check (it reads them with administrator rights and refuses until the person has seen a warning).
    /// </summary>
    public const string CouldNotCheckWarning = "Puddle Jumper could not look at what is set up on this PC, so it cannot tell whether Tor is here. If it is, and it gives people whose internet is censored a private way into Tor, it works best while this PC's address stays secret, and Puddle Jumper shows that address to everyone it helps. We recommend you do not set Puddle Jumper up here unless you know Tor is not used that way.";

    /// <summary>
    /// The warning shown when the person said yes to <see cref="CouldNotCheckWarning"/> (or was not warned) and the helper, which reads this PC's services with administrator rights, then refused with
    /// <c>ElevatedWhy.TorFoundNotChecked</c> (Tor whose settings could not be read or fully checked) before changing anything; or when an older helper refused with <c>ElevatedWhy.TorBridgeNotConfirmed</c>,
    /// which does not say what it found, and the app's second look still cannot see a bridge. It says Tor is here, and that nothing was changed. A bridge the helper finds (<c>ElevatedWhy.TorBridgeFound</c>)
    /// is asked about with <see cref="BridgeWarning"/> instead. A yes to "cannot tell" is not taken as a yes to this (sgc-labs/PuddleJumper#2).
    /// </summary>
    public const string FoundAfterAllWarning = "Puddle Jumper looked again, with permission to see more, and Tor is set up on this PC. Nothing was changed. If it gives people whose internet is censored a private way into Tor, it works best while this PC's address stays secret, and Puddle Jumper shows that address to everyone it helps. We recommend you do not set Puddle Jumper up here unless you know Tor is not used that way.";

    /// <summary>What a yes to <paramref name="warning"/> covers (<see cref="TorYes"/>); <see cref="TorYes.None"/> for <see cref="CouldNotCheckWarning"/>, null, or any other text.</summary>
    public static TorYes YesTo(string? warning) => warning switch
    {
        BridgeWarning => TorYes.Bridge,
        UnreadableWarning or FoundAfterAllWarning => TorYes.NotChecked,
        _ => TorYes.None,
    };

    /// <summary>"bridge" when the torrc makes tor a bridge; "unknown" when that cannot be told (no torrc that could be read, or one that includes others); otherwise empty.</summary>
    public static string BridgeKind(string? text)
    {
        if (text is null) { return "unknown"; }
        List<string> lines = Lines(text);
        if (lines.Exists(l => BridgeRelay().IsMatch(l))) { return "bridge"; }
        if (lines.Exists(l => Include().IsMatch(l))) { return "unknown"; }
        return string.Empty;
    }

    /// <summary>The ports a torrc listens on or reserves (relay, directory, socks, control, metrics and transport ports); the ones marked NoListen are only advertised and not counted.</summary>
    public static IReadOnlyList<int> Ports(string? text)
    {
        if (text is null) { return []; }
        SortedSet<int> ports = [];
        foreach (string line in Lines(text))
        {
            Match m = PortLine().Match(line);
            if (m.Success)
            {
                if (NoListen().IsMatch(m.Groups[2].Value)) { continue; }
                AddPort(ports, m.Groups[1].Value);
                continue;
            }
            Match transport = TransportLine().Match(line);
            if (transport.Success) { AddPort(ports, transport.Groups[1].Value); }
        }
        return [.. ports];
    }

    private static void AddPort(SortedSet<int> ports, string token)
    {
        Match last = LastNumber().Match(token);
        if (last.Success && int.TryParse(last.Groups[1].Value, out int port) && port is > 0 and <= 65535) { _ = ports.Add(port); }
    }

    private static List<string> Lines(string text)
    {
        List<string> lines = [];
        foreach (string raw in text.Split('\n'))
        {
            string line = Comment().Replace(raw.TrimEnd('\r'), string.Empty).Trim();
            if (line.Length > 0) { lines.Add(line); }
        }
        return lines;
    }

    [GeneratedRegex("^\\s*\"([^\"]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedExe();

    [GeneratedRegex(@"^\s*(.+?\.exe)(?=\s|\z)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex BareExe();

    [GeneratedRegex("(?:^|\\s)\"?-f\"?\\s+(?:\"([^\"]+)\"|(\\S+))", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TorrcArg();

    [GeneratedRegex(@"(^|\s)#.*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Comment();

    [GeneratedRegex(@"^BridgeRelay\s+1\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex BridgeRelay();

    [GeneratedRegex(@"^%include\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Include();

    [GeneratedRegex(@"^(?:ORPort|DirPort|ExtORPort|SocksPort|ControlPort|MetricsPort|TransPort|DNSPort)\s+(\S+)(.*)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PortLine();

    [GeneratedRegex(@"\bNoListen\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NoListen();

    [GeneratedRegex(@"^ServerTransportListenAddr\s+\S+\s+(\S*:\d+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TransportLine();

    [GeneratedRegex(@"(?:^|:)(\d+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex LastNumber();
}
