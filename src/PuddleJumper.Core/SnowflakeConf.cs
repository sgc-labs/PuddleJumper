// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>What snowflake.conf holds, with the keys and ranges that the Go host parses.</summary>
/// <remarks>
/// <para>0 is no limit for Capacity, CapGB (1 GB = 1,000,000 KB) and RateMbit. CapDay is the day a period starts. CapSpread also stops for
/// the day once a thirtieth of the cap is used (<see cref="DailyShareKB"/>).</para>
/// <para>With Enabled off the host reports "off". GeoIP and GeoIPv6 mean that the country files geoip and geoip6 are beside the conf.
/// TestRun points every server at a closed port on 127.0.0.1, so nothing leaves the PC. The totals are kept whatever KeepLogs says.</para>
/// <para>PauseOnMetered is off when the conf does not say, so older proxies behave as before; new ones get it on
/// (<see cref="SnowflakeSetup.PauseOnMeteredUnlessSaid"/>).</para>
/// </remarks>
public sealed record SnowflakeSettings(int Capacity, int MetricsPort, int CapGB, int CapDay, bool PauseOnBattery, bool Enabled, bool GeoIP = false, bool GeoIPv6 = false, bool TestRun = false, bool KeepLogs = true, bool CapSpread = false, bool PauseOnMetered = false, int RateMbit = 0)
{
    /// <summary>
    /// A day's share of a monthly cap: a thirtieth, rounded down, as DailyShareKB in snowflake\host\state.go. 0 for no cap.
    /// </summary>
    public static long DailyShareKB(int capGB) => capGB <= 0 ? 0 : capGB * 1_000_000L / 30;

    /// <summary>For a new proxy; the port is chosen at setup.</summary>
    public static SnowflakeSettings Default(int metricsPort) => new(10, metricsPort, 0, 1, false, true);
}

/// <summary>
/// Writes and reads snowflake.conf as strictly as the host does (<c>ParseConfig</c> in snowflake/host/config.go), so nothing else can reach
/// the file: ASCII, at most 4 KB, one Key=Value a line, known keys once each, numbers in range with no sign or leading zero, test endpoints
/// only for a test proxy.
/// </summary>
public static partial class SnowflakeConf
{
    public const int MaxBytes = 4096;

    private static readonly (string Key, int Low, int High)[] Ranges =
    [
        ("Capacity", 0, 200), ("MetricsPort", 1024, 65535), ("CapGB", 0, 999999), ("CapDay", 1, 28), ("PauseOnBattery", 0, 1), ("Enabled", 0, 1),
    ];

    private const string RateKey = "RateMbit";

    /// <summary>The keys that <see cref="Write"/> puts in only when there is something to say.</summary>
    private static readonly string[] SometimesWritten = ["CapSpread", "PauseOnMetered", RateKey, "GeoIP", "GeoIPv6", "KeepLogs", "TestRun"];

    private static readonly (string Key, string Value)[] TestEndpoints =
    [
        ("Broker", "http://127.0.0.1:9/"), ("Relay", "ws://127.0.0.1:9/"), ("Stun", "stun:127.0.0.1:9"), ("NatProbe", "http://127.0.0.1:9/"),
    ];

    /// <exception cref="ArgumentException">A value is out of its range.</exception>
    public static string Write(SnowflakeSettings s)
    {
        ArgumentNullException.ThrowIfNull(s);
        int[] values = [s.Capacity, s.MetricsPort, s.CapGB, s.CapDay, s.PauseOnBattery ? 1 : 0, s.Enabled ? 1 : 0];
        StringBuilder text = new();
        text.Append("# Snowflake proxy settings, written by SGC Labs' setup. The proxy refuses the whole file if any key is unknown or any value is out of range.\r\n");
        for (int i = 0; i < Ranges.Length; i++)
        {
            (string key, int low, int high) = Ranges[i];
            if (values[i] < low || values[i] > high) { throw new ArgumentException($"{key}: {values[i]} is not a whole number from {low} to {high}."); }
            text.Append(key).Append('=').Append(values[i]).Append("\r\n");
        }
        if (s.CapSpread) { text.Append("CapSpread=1\r\n"); }   // only when on, as the proxy's own Format writes it
        // the same: a conf from before the setting stays the file it was
        if (s.PauseOnMetered) { text.Append("PauseOnMetered=1\r\n"); }
        if (s.RateMbit is < 0 or > SnowflakeProxy.MaxMbit) { throw new ArgumentException($"{RateKey}: {s.RateMbit} is not a whole number from 0 to {SnowflakeProxy.MaxMbit}."); }
        // the same: an earlier program refuses the line
        if (s.RateMbit > 0) { text.Append(RateKey).Append('=').Append(s.RateMbit).Append("\r\n"); }
        if (s.GeoIP) { text.Append("GeoIP=geoip\r\n"); }
        if (s.GeoIPv6) { text.Append("GeoIPv6=geoip6\r\n"); }
        if (!s.KeepLogs) { text.Append("KeepLogs=0\r\n"); }   // written only when off: a conf that keeps logs is the file it always was
        if (s.TestRun)
        {
            text.Append("TestRun=1\r\n");
            foreach ((string key, string value) in TestEndpoints) { text.Append(key).Append('=').Append(value).Append("\r\n"); }
        }
        return text.ToString();
    }

    /// <summary>False, with a reason, for a text that <see cref="Write"/> could not have made.</summary>
    public static bool TryParse(string? text, out SnowflakeSettings? settings, out string why)
    {
        settings = null;
        why = string.Empty;
        if (text is null || text.Length > MaxBytes) { why = "empty or over 4 KB"; return false; }
        if (text.Any(c => (c < 0x20 && c is not ('\r' or '\n')) || c > 0x7E)) { why = "has characters other than plain ASCII"; return false; }
        Dictionary<string, string> seen = new(StringComparer.Ordinal);
        foreach (string line in text.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.Length == 0 || line[0] == '#') { continue; }
            Match m = KeyValue().Match(line);
            if (!m.Success) { why = "a line is not Key=Value"; return false; }
            if (!seen.TryAdd(m.Groups[1].Value, m.Groups[2].Value)) { why = $"{m.Groups[1].Value} is given twice"; return false; }
        }
        Dictionary<string, int> numbers = [];
        foreach ((string key, int low, int high) in Ranges)
        {
            if (!seen.Remove(key, out string? v))
            {
                if (key == "MetricsPort") { why = "no MetricsPort"; return false; }
                numbers[key] = key switch { "Capacity" => 10, "CapDay" => 1, "Enabled" => 1, _ => 0 };
                continue;
            }
            if (InRange(v, low, high) is not { } n) { why = $"{key} is not a whole number from {low} to {high}"; return false; }
            numbers[key] = n;
        }
        if (!TakeFlag(seen, "CapSpread", unsaid: false, out bool spread, out why)) { return false; }
        if (!TakeFlag(seen, "PauseOnMetered", unsaid: false, out bool metered, out why)) { return false; }
        int rate = 0;
        if (seen.Remove(RateKey, out string? said))
        {
            if (InRange(said, 0, SnowflakeProxy.MaxMbit) is not { } mbit) { why = $"{RateKey} is not a whole number from 0 to {SnowflakeProxy.MaxMbit}"; return false; }
            rate = mbit;
        }
        if (!TakeFile(seen, "GeoIP", "geoip", out bool geo, out why)) { return false; }
        if (!TakeFile(seen, "GeoIPv6", "geoip6", out bool geo6, out why)) { return false; }
        if (!TakeFlag(seen, "KeepLogs", unsaid: true, out bool keepLogs, out why)) { return false; }
        if (!TakeFlag(seen, "TestRun", unsaid: false, out bool test, out why)) { return false; }
        foreach ((string key, string value) in TestEndpoints)
        {
            bool has = seen.Remove(key, out string? e);
            if (test && (!has || e != value)) { why = $"a test proxy's {key} must be {value}"; return false; }
            if (!test && has) { why = $"{key} may only be set for a test proxy"; return false; }
        }
        if (seen.Count > 0) { why = $"a key Puddle Jumper does not write: {seen.Keys.First()}"; return false; }
        settings = new SnowflakeSettings(
            Capacity: numbers["Capacity"],
            MetricsPort: numbers["MetricsPort"],
            CapGB: numbers["CapGB"],
            CapDay: numbers["CapDay"],
            PauseOnBattery: numbers["PauseOnBattery"] == 1,
            Enabled: numbers["Enabled"] == 1,
            GeoIP: geo,
            GeoIPv6: geo6,
            TestRun: test,
            KeepLogs: keepLogs,
            CapSpread: spread,
            PauseOnMetered: metered,
            RateMbit: rate);
        return true;
    }

    /// <summary>Takes a switch out of <paramref name="seen"/>. False, with a reason, when it is there and is not 0 or 1.</summary>
    private static bool TakeFlag(Dictionary<string, string> seen, string key, bool unsaid, out bool on, out string why)
    {
        on = unsaid;
        why = string.Empty;
        if (!seen.Remove(key, out string? value)) { return true; }
        if (value is not ("0" or "1")) { why = $"{key} is not 0 or 1"; return false; }
        on = value == "1";
        return true;
    }

    /// <summary>The same for a country file, which can have one name only.</summary>
    private static bool TakeFile(Dictionary<string, string> seen, string key, string name, out bool there, out string why)
    {
        there = seen.Remove(key, out string? value);
        why = there && value != name ? $"{key} is not {name}" : string.Empty;
        return why.Length == 0;
    }

    /// <summary>What can still be read of a damaged settings file (<see cref="Salvage"/>).</summary>
    /// <param name="Settings">The starting value for any setting whose line is not whole and in range; the lowest port when
    /// <paramref name="PortKnown"/> is false.</param>
    /// <param name="LimitKnown">False when the monthly data limit, its day, its spreading or the speed limit may be lost.</param>
    public sealed record Salvaged(SnowflakeSettings Settings, bool LimitKnown, bool PortKnown);

    /// <summary>
    /// Reads each line of a damaged settings file by itself. A line that was cut short (the last one, with no line end), is out of range,
    /// or is given twice with two values is not read. A line that is written only when its setting is on counts as "off" only where nothing
    /// else is damaged; an unknown name is damage too, as it may be such a line with a letter wrong. A test proxy stays one: it must never
    /// contact the real servers.
    /// </summary>
    /// <param name="text">Null when there is no file.</param>
    public static Salvaged Salvage(string? text)
    {
        SnowflakeSettings start = SnowflakeSetup.StartingSettings;
        string all = text is null || text.Length > MaxBytes ? string.Empty : text;
        string[] lines = all.Split('\n');
        // Write ends every line, so what follows the last line end is a line cut short
        bool whole = lines[^1].Length == 0 && all.Length != 0;
        // the line before the speed limit's place and the one after it are both there with nothing between: none was written, unless the
        // whole line went from a file damaged elsewhere too
        bool noRate = false;
        string above = string.Empty;
        Dictionary<string, string?> seen = new(StringComparer.Ordinal);
        foreach (string line in lines[..^1].Select(l => l.TrimEnd('\r')))
        {
            if (line.Length == 0 || line[0] == '#') { above = string.Empty; continue; }
            Match m = KeyValue().Match(line);
            if (!m.Success) { whole = false; above = string.Empty; continue; }
            string key = m.Groups[1].Value, value = m.Groups[2].Value;
            noRate |= (above is "Enabled" or "CapSpread" or "PauseOnMetered") && (key is "GeoIP" or "GeoIPv6" or "KeepLogs" or "TestRun");
            above = key;
            seen[key] = seen.TryGetValue(key, out string? before) && before != value ? null : value;
        }
        whole &= Ranges.All(r => seen.ContainsKey(r.Key)) && seen.Keys.All(k => Ranges.Any(r => r.Key == k) || SometimesWritten.Contains(k) || TestEndpoints.Any(e => e.Key == k));
        int? Number(string key)
        {
            (_, int low, int high) = Ranges.First(r => r.Key == key);
            return seen.GetValueOrDefault(key) is { } v ? InRange(v, low, high) : null;
        }
        bool? Flag(string key) => seen.GetValueOrDefault(key) switch { "1" => true, "0" => false, _ => seen.ContainsKey(key) || !whole ? null : false };
        int? cap = Number("CapGB"), day = Number("CapDay"), port = Number("MetricsPort");
        bool? spread = Flag("CapSpread");
        // written only when there is a limit, as the flags are when on
        int? rate = seen.GetValueOrDefault(RateKey) is { } said ? InRange(said, 0, SnowflakeProxy.MaxMbit) : seen.ContainsKey(RateKey) || !(whole || noRate) ? null : 0;
        return new Salvaged(
            start with
            {
                Capacity = Number("Capacity") ?? start.Capacity,
                MetricsPort = port ?? start.MetricsPort,
                CapGB = cap ?? start.CapGB,
                CapDay = day ?? start.CapDay,
                CapSpread = spread ?? false,
                PauseOnBattery = Number("PauseOnBattery") is { } battery ? battery == 1 : start.PauseOnBattery,
                PauseOnMetered = Flag("PauseOnMetered") ?? start.PauseOnMetered,
                Enabled = Number("Enabled") is not 0,
                GeoIP = seen.GetValueOrDefault("GeoIP") == "geoip",
                GeoIPv6 = seen.GetValueOrDefault("GeoIPv6") == "geoip6",
                KeepLogs = seen.GetValueOrDefault("KeepLogs") != "0",
                // only a test proxy has those lines
                TestRun = seen.GetValueOrDefault("TestRun") == "1" || TestEndpoints.Any(e => seen.ContainsKey(e.Key)),
                RateMbit = rate ?? 0,
            },
            LimitKnown: rate is not null && (cap == 0 || (cap is not null && day is not null && spread is not null)),
            PortKnown: port is not null);
    }

    /// <summary>Null for a sign, a leading zero, or a number out of range.</summary>
    private static int? InRange(string value, int low, int high) =>
        Number().IsMatch(value) && int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) && n >= low && n <= high ? n : null;

    [GeneratedRegex("^([A-Za-z0-9]{1,32})=(.*)\\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyValue();

    [GeneratedRegex("^(0|[1-9][0-9]{0,8})\\z", RegexOptions.CultureInvariant)]
    private static partial Regex Number();
}