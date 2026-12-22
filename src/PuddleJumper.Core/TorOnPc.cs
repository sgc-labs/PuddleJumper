// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>A Windows service that runs tor.exe, with its torrc path, the torrc text (null if missing or not fully read) and its tor.exe path.</summary>
/// <param name="Torrc">The torrc path from the service's command line, or empty.</param>
/// <param name="Exe">The tor.exe path from the service's command line, or empty if it could not be found.</param>
/// <param name="AdminOnlyTorrc">True when only administrators can change the torrc the text was read from, and every folder above it. A file it names is used only then.</param>
/// <param name="SaysMore">True when the service's command line gives tor more than a torrc (<see cref="TorOnPc.SaysMore"/>), or tor has a file of defaults
/// or may have one (<see cref="WindowsPcInventory.DefaultsAreThere"/>), so the torrc alone does not say what tor is.</param>
public sealed record TorService(string Name, string Torrc, string? Text, string Exe = "", bool AdminOnlyTorrc = false, bool SaysMore = false);

/// <summary>
/// What a yes to a Tor warning covers when the app passes it to the setup. A yes to the bridge warning covers any Tor.
/// A yes to unreadable Tor covers only that, and a yes to "cannot tell" covers nothing. An unknown is never taken as a bridge yes.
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
/// What a tor service's torrc means for a Snowflake proxy beside it: whether it makes tor a bridge, and which ports it uses.
/// Running both exposes this PC's address, which a bridge keeps hidden, and the proxy's status page must not take a tor port.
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
    /// True when a service's command line holds anything besides tor.exe, <c>--nt-service</c> and one <c>-f</c> with its torrc: tor takes any of its options
    /// there, and a second file of them (<c>--defaults-torrc</c>), and neither is read here.
    /// </summary>
    public static bool SaysMore(string imagePath)
    {
        ArgumentNullException.ThrowIfNull(imagePath);
        Match exe = QuotedExe().Match(imagePath) is { Success: true } quoted ? quoted : BareExe().Match(imagePath);
        string rest = exe.Success ? imagePath[(exe.Index + exe.Length)..] : imagePath;
        return NtService().Replace(TorrcArg().Replace(rest, " ", 1), " ").Trim().Length > 0;
    }

    /// <summary>
    /// The warning to show before setting up beside these tor services, or null when there is no reason to warn.
    /// It is a warning, not a stop: the app shows it under its heading (<see cref="Headline"/>) with the buttons Start sharing anyway and Do not start sharing, and the person may go ahead.
    /// Every warning says "bridge", and <see cref="LearnMore"/> explains it. No warning says "relay".
    /// </summary>
    public static string? Warning(IEnumerable<TorService> services) => YesNeeded(services) switch
    {
        TorYes.Bridge => BridgeWarning,
        // "Unknown" is also a torrc that was read but includes others, which are not followed: "fully checked" keeps the sentence true of that too.
        TorYes.NotChecked => UnreadableWarning,
        _ => null,
    };

    /// <summary>
    /// The yes a setup beside these tor services needs: Bridge if one is a bridge, NotChecked if none is but one cannot be ruled out, else None.
    /// Callers decide from this, not from the warning text, so a bridge is never mistaken for unchecked Tor.
    /// </summary>
    public static TorYes YesNeeded(IEnumerable<TorService> services)
    {
        ArgumentNullException.ThrowIfNull(services);
        List<string> kinds = [.. services.Select(t => BridgeKind(t.Text) is { Length: > 0 } kind ? kind : t.SaysMore ? "unknown" : string.Empty)];
        if (kinds.Contains("bridge")) { return TorYes.Bridge; }
        return kinds.Contains("unknown") ? TorYes.NotChecked : TorYes.None;
    }

    /// <summary>The warning for Tor set up as a bridge, shown when the app or the helper (<c>ElevatedWhy.TorBridgeFound</c>) finds one.</summary>
    public const string BridgeWarning = "A bridge's address should stay secret, and everyone you help can see this PC's address. We recommend you do not share here.";

    /// <summary>The warning for Tor whose settings could not be read or fully checked: Tor is known to be here.</summary>
    public const string UnreadableWarning = "Its settings could not be fully checked, so it may be a bridge. A bridge's address should stay secret, and everyone you help can see this PC's address. If you are not sure, do not share here.";

    /// <summary>
    /// The warning for when the app cannot read this PC's services at all (the read was refused or failed), so it cannot tell whether Tor is here. It does not say Tor is.
    /// The person is asked and can go ahead. Otherwise the helper's own check, which reads the services with administrator rights,
    /// would refuse until the person had seen a warning and send them round again.
    /// </summary>
    public const string CouldNotCheckWarning = "If this PC has a Tor bridge, its address should stay secret, and everyone you help can see this PC's address. If you are not sure, do not share here.";

    /// <summary>
    /// The warning shown after the person said yes to <see cref="CouldNotCheckWarning"/> (or was not warned) and the helper, reading services with administrator rights, then refused before changing anything.
    /// That is <c>ElevatedWhy.TorFoundNotChecked</c> (Tor whose settings could not be read or fully checked), or <c>ElevatedWhy.TorBridgeNotConfirmed</c> from an older helper when the app's second look still sees no bridge.
    /// It says Tor is here and that nothing was changed. A yes to "cannot tell" does not count as a yes to this.
    /// A bridge the helper finds (<c>ElevatedWhy.TorBridgeFound</c>) is asked about with <see cref="BridgeWarning"/> instead.
    /// </summary>
    public const string FoundAfterAllWarning = "This may be a Tor bridge. A bridge's address should stay secret, and everyone you help can see this PC's address. If you are not sure, do not share here. Nothing was changed.";

    /// <summary>What a yes to <paramref name="warning"/> covers (<see cref="TorYes"/>); <see cref="TorYes.None"/> for <see cref="CouldNotCheckWarning"/>, null, or any other text.</summary>
    public static TorYes YesTo(string? warning) => warning switch
    {
        BridgeWarning => TorYes.Bridge,
        UnreadableWarning or FoundAfterAllWarning => TorYes.NotChecked,
        _ => TorYes.None,
    };

    /// <summary>
    /// The heading over <paramref name="warning"/>: what was found, first. Each warning's line then says what it means and what we recommend.
    /// A bridge's settings count whether its service runs or is stopped, so the bridge's heading says the PC has one, not that it runs one.
    /// </summary>
    /// <exception cref="ArgumentException">For text that is not one of the four warnings: every warning the app shows is one of them.</exception>
    public static string Headline(string warning) => warning switch
    {
        BridgeWarning => "This PC has a Tor bridge",
        UnreadableWarning => "Tor is set up on this PC",
        CouldNotCheckWarning => "Puddle Jumper could not check for Tor",
        FoundAfterAllWarning => "Tor is set up on this PC after all",
        _ => throw new ArgumentException("not one of the Tor warnings", nameof(warning)),
    };

    /// <summary>What a bridge is, in plain words, behind Learn more under every warning, since each says the word.</summary>
    public const string LearnMore = "A Tor bridge gives people whose internet is censored a private way into Tor.";

    /// <summary>
    /// "bridge" if the torrc makes tor a bridge; "unknown" if it cannot be told (no readable torrc, one tor itself would not take, one that includes others,
    /// or a BridgeRelay line that says neither 0 nor 1, the two values tor takes); otherwise empty.
    /// </summary>
    public static string BridgeKind(string? text)
    {
        if (text is null) { return "unknown"; }
        IReadOnlyList<TorrcLine> lines = Torrc.Read(text, out bool whole);
        List<string> said = [.. lines.Where(IsBridgeRelay).Select(l => l.Value)];
        if (said.Contains("1")) { return "bridge"; }
        return whole && said.TrueForAll(v => v == "0") && !lines.Any(l => l.Is("%include")) ? string.Empty : "unknown";
    }

    /// <summary>Tor still takes the start of an option's name for the first option that begins with it; from "BridgeRel" on that is this one.</summary>
    private static bool IsBridgeRelay(TorrcLine line) =>
        line.Option.Length >= "BridgeRel".Length && "BridgeRelay".StartsWith(line.Option, StringComparison.OrdinalIgnoreCase);

    /// <summary>The ports a torrc listens on or reserves (relay, directory, socks, HTTP tunnel, control, metrics, transport). Ports marked NoListen are only advertised, so they are skipped.</summary>
    public static IReadOnlyList<int> Ports(string? text)
    {
        if (text is null) { return []; }
        SortedSet<int> ports = [];
        foreach (TorrcLine line in Torrc.Read(text, out _))
        {
            if (PortOptions.Contains(line.Option))
            {
                Match port = PortValue().Match(line.Value);
                if (port.Success && !NoListen().IsMatch(port.Groups[2].Value)) { AddPort(ports, port.Groups[1].Value); }
            }
            else if (line.Is("ServerTransportListenAddr"))
            {
                Match transport = TransportValue().Match(line.Value);
                if (transport.Success) { AddPort(ports, transport.Groups[1].Value); }
            }
        }
        return [.. ports];
    }

    /// <summary>Every option of tor's that opens a port of its own (VPORT in tor's src/app/config/config.c).</summary>
    private static readonly HashSet<string> PortOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "ORPort", "DirPort", "ExtORPort", "SocksPort", "HTTPTunnelPort", "ControlPort", "MetricsPort", "TransPort", "NATDPort", "DNSPort",
    };

    private static void AddPort(SortedSet<int> ports, string token)
    {
        Match last = LastNumber().Match(token);
        if (last.Success && int.TryParse(last.Groups[1].Value, out int port) && port is > 0 and <= 65535) { _ = ports.Add(port); }
    }

    [GeneratedRegex("^\\s*\"([^\"]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedExe();

    [GeneratedRegex(@"^\s*(.+?\.exe)(?=\s|\z)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex BareExe();

    [GeneratedRegex("(?:^|\\s)\"?-f\"?\\s+(?:\"([^\"]+)\"|(\\S+))", RegexOptions.CultureInvariant)]   // tor looks at the case: "-F" is not "-f"
    private static partial Regex TorrcArg();

    [GeneratedRegex("(?:^|\\s)\"?--?nt-service\"?(?=\\s|\\z)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NtService();

    [GeneratedRegex(@"^\s*(\S+)(.*)\z", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex PortValue();

    [GeneratedRegex(@"\bNoListen\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NoListen();

    [GeneratedRegex(@"^\s*\S+\s+(\S*:\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex TransportValue();

    [GeneratedRegex(@"(?:^|:)(\d+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex LastNumber();
}
