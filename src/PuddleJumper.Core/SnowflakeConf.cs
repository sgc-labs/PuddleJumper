// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>The settings of a Snowflake proxy, as its snowflake.conf holds them (the same keys and ranges the Go host parses).</summary>
/// <param name="Capacity">People at once, 0 (no limit) to 200.</param>
/// <param name="MetricsPort">The port of the status page on 127.0.0.1, 1024 to 65535.</param>
/// <param name="CapGB">The data cap for a period in GB (1 GB is 1,000,000 KB), 0 for none, up to 999999.</param>
/// <param name="CapDay">The day of the month a period starts, 1 to 28.</param>
/// <param name="PauseOnBattery">Pause while the PC runs on battery.</param>
/// <param name="Enabled">Switched on; false makes the host report "off".</param>
/// <param name="GeoIP">The IPv4 country file is beside the conf (named geoip).</param>
/// <param name="GeoIPv6">The IPv6 country file is beside the conf (named geoip6).</param>
/// <param name="TestRun">A test proxy: its broker, relay, STUN and NAT probe are a closed port on 127.0.0.1, so nothing leaves the PC.</param>
/// <param name="KeepLogs">The proxy writes its log and its crash log (data\snowflake.log, data\crash.log); false sends both nowhere. Its totals (data\state.json) are kept either way. On when the conf does not say.</param>
/// <param name="CapSpread">Also stop for the rest of the day once the day has used a thirtieth of the cap (<see cref="DailyShareKB"/>), so the month's data is not all used in the first days; only with a cap (issue sgc-labs/Chappaai#204). Written only when on.</param>
/// <param name="PauseOnMetered">Pause while Windows says this PC's connection is metered (issue #23): off when the conf does not say, so a proxy set up before the setting keeps doing what it did; written only when on. A new proxy is set up with it on (<see cref="SnowflakeSetup.PauseOnMeteredUnlessSaid"/>).</param>
public sealed record SnowflakeSettings(int Capacity, int MetricsPort, int CapGB, int CapDay, bool PauseOnBattery, bool Enabled, bool GeoIP = false, bool GeoIPv6 = false, bool TestRun = false, bool KeepLogs = true, bool CapSpread = false, bool PauseOnMetered = false)
{
    /// <summary>
    /// A day's share of a monthly cap of <paramref name="capGB"/> GB (1 GB is 1,000,000 KB) when it is spread across the month: a thirtieth of it,
    /// rounded down, in KB (the same function as the proxy's DailyShareKB in snowflake\host\state.go). 0 for no cap.
    /// </summary>
    public static long DailyShareKB(int capGB) => capGB <= 0 ? 0 : capGB * 1_000_000L / 30;

    /// <summary>The settings for a new proxy (10 at once, no cap, switched on); the port is chosen at setup.</summary>
    public static SnowflakeSettings Default(int metricsPort) => new(10, metricsPort, 0, 1, false, true);
}

/// <summary>
/// Writes and reads snowflake.conf as strictly as the host does (port of New-SnowflakeConf and ConvertFrom-SnowflakeConf from
/// tools\ChappaaiSnowflake.ps1): ASCII, at most 4 KB, one Key=Value per line, known keys only and each once, numbers in range with no
/// sign or leading zero, and the test endpoints only for a test proxy. Nothing else can reach the file.
/// </summary>
public static partial class SnowflakeConf
{
    /// <summary>The most bytes a conf may have.</summary>
    public const int MostBytes = 4096;

    private static readonly (string Key, int Low, int High)[] Ranges =
    [
        ("Capacity", 0, 200), ("MetricsPort", 1024, 65535), ("CapGB", 0, 999999), ("CapDay", 1, 28), ("PauseOnBattery", 0, 1), ("Enabled", 0, 1),
    ];

    private static readonly (string Key, string Value)[] TestEndpoints =
    [
        ("Broker", "http://127.0.0.1:9/"), ("Relay", "ws://127.0.0.1:9/"), ("Stun", "stun:127.0.0.1:9"), ("NatProbe", "http://127.0.0.1:9/"),
    ];

    /// <summary>The conf text for settings, CRLF lines.</summary>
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
        if (s.PauseOnMetered) { text.Append("PauseOnMetered=1\r\n"); }   // the same: a conf from before the setting is the file it always was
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

    /// <summary>The settings in a conf, or false (with a reason) when it is not one <see cref="Write"/> could have made.</summary>
    public static bool TryParse(string? text, out SnowflakeSettings? settings, out string why)
    {
        settings = null;
        why = string.Empty;
        if (text is null || text.Length > MostBytes) { why = "empty or over 4 KB"; return false; }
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
            if (!Number().IsMatch(v) || !int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) || n < low || n > high) { why = $"{key} is not a whole number from {low} to {high}"; return false; }
            numbers[key] = n;
        }
        bool spread = false;
        if (seen.Remove("CapSpread", out string? sp)) { if (sp is not ("0" or "1")) { why = "CapSpread is not 0 or 1"; return false; } spread = sp == "1"; }
        bool metered = false;
        if (seen.Remove("PauseOnMetered", out string? pm)) { if (pm is not ("0" or "1")) { why = "PauseOnMetered is not 0 or 1"; return false; } metered = pm == "1"; }
        bool geo = false, geo6 = false;
        if (seen.Remove("GeoIP", out string? g)) { if (g != "geoip") { why = "GeoIP is not geoip"; return false; } geo = true; }
        if (seen.Remove("GeoIPv6", out string? g6)) { if (g6 != "geoip6") { why = "GeoIPv6 is not geoip6"; return false; } geo6 = true; }
        bool keepLogs = true;
        if (seen.Remove("KeepLogs", out string? k)) { if (k is not ("0" or "1")) { why = "KeepLogs is not 0 or 1"; return false; } keepLogs = k == "1"; }
        bool test = false;
        if (seen.Remove("TestRun", out string? t)) { if (t is not ("0" or "1")) { why = "TestRun is not 0 or 1"; return false; } test = t == "1"; }
        foreach ((string key, string value) in TestEndpoints)
        {
            bool has = seen.Remove(key, out string? e);
            if (test && (!has || e != value)) { why = $"a test proxy's {key} must be {value}"; return false; }
            if (!test && has) { why = $"{key} may only be set for a test proxy"; return false; }
        }
        if (seen.Count > 0) { why = $"a key Chappa'ai does not write: {seen.Keys.First()}"; return false; }
        settings = new SnowflakeSettings(numbers["Capacity"], numbers["MetricsPort"], numbers["CapGB"], numbers["CapDay"], numbers["PauseOnBattery"] == 1, numbers["Enabled"] == 1, geo, geo6, test, keepLogs, spread, metered);
        return true;
    }

    [GeneratedRegex("^([A-Za-z0-9]{1,32})=(.*)\\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyValue();

    [GeneratedRegex("^(0|[1-9][0-9]{0,8})\\z", RegexOptions.CultureInvariant)]
    private static partial Regex Number();
}