// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;
using System.Globalization;

namespace PuddleJumper.Core;

/// <summary>What the Snowflake host says it is doing (sgc_snowflake_state).</summary>
public enum ProxyState
{
    /// <summary>A state this version does not know.</summary>
    Unknown,

    /// <summary>Started, not yet polling for people to help.</summary>
    Starting,

    /// <summary>Running: polling the broker and helping whoever is sent.</summary>
    Running,

    /// <summary>Paused by the person.</summary>
    PausedByUser,

    /// <summary>Paused while the PC runs on battery.</summary>
    PausedOnBattery,

    /// <summary>Paused while Windows reports a metered connection; resumes a minute after it stops.</summary>
    PausedOnMetered,

    /// <summary>Paused because the data cap for this period is used.</summary>
    PausedByCap,

    /// <summary>Paused because a data limit is set and how much of it is used was lost. Only the person's start ends it.</summary>
    PausedForLostTotals,

    /// <summary>Paused because a data limit is set and the totals cannot be saved. It goes on by itself once they can be.</summary>
    PausedUntilSaved,

    /// <summary>Switched off in its settings.</summary>
    Off,

    /// <summary>The proxy library failed.</summary>
    Error,
}

/// <summary>
/// What Windows last told the proxy about how this PC's connection is charged (<c>sgc_snowflake_connection_cost</c>).
/// The proxy only asks while pausing on metered connections is on.
/// </summary>
public enum ConnectionCost
{
    /// <summary>The page does not say: a proxy program from before the setting, which would also refuse a settings file that has it.</summary>
    NotReported,

    /// <summary>The setting is off, so the cost is not looked at.</summary>
    NotChecked,

    /// <summary>Windows says the connection is not metered.</summary>
    Unmetered,

    /// <summary>Windows says the connection is metered (charged by the amount used, or with a data limit) or roaming.</summary>
    Metered,

    /// <summary>Windows says this PC has no network.</summary>
    NoNetwork,

    /// <summary>Windows does not say (or could not be asked): sharing carries on as if it were not metered.</summary>
    Unknown,
}

/// <summary>
/// Which kinds of visitor the network suits, from the NAT type the proxy library found. See <c>docs\proxy-host-facts.md</c>.
/// </summary>
public enum NetworkReach
{
    /// <summary>Not found out yet (the check has not run, or it did not finish), or a type this version does not know.</summary>
    NotKnown,

    /// <summary>Every kind of visitor: the library's <c>open</c>, or its older <c>unrestricted</c>.</summary>
    EveryKind,

    /// <summary>Fewer kinds of visitor: the library's <c>moderate</c> or <c>strict</c>, or its older <c>restricted</c>.</summary>
    FewerKinds,
}

/// <summary>One reading of the Snowflake host's local metrics page. Times are null when the host has none (never, or none due).</summary>
public sealed record SnowflakeReading
{
    /// <summary>The host's state.</summary>
    public ProxyState State { get; init; }

    /// <summary>People connected through the proxy now.</summary>
    public long ClientsNow { get; init; }

    /// <summary>While <see cref="State"/> is <see cref="ProxyState.PausedByUser"/>: the person's stop as kept on file, or null when it could not be read.</summary>
    public StopFound? Stop { get; init; }

    /// <summary>
    /// People matched with this proxy whose connection did not open, counted in a row since the last one that did, in this run (<c>sgc_snowflake_unopened_in_a_row</c>).
    /// 0 when the proxy does not report it.
    /// </summary>
    public long UnopenedInARow { get; init; }

    /// <summary>
    /// The NAT type as the proxy library names it: "unknown", "open", "moderate" or "strict". The older names "unrestricted" and "restricted" are also read.
    /// Use <see cref="Reach"/> for what it means.
    /// </summary>
    public string NatType { get; init; } = "unknown";

    /// <summary>Which kinds of visitor the proxy's network suits, from <see cref="NatType"/>.</summary>
    public NetworkReach Reach => NatType switch
    {
        "open" or "unrestricted" => NetworkReach.EveryKind,
        "moderate" or "strict" or "restricted" => NetworkReach.FewerKinds,
        _ => NetworkReach.NotKnown,
    };

    /// <summary>Whether the last poll of the Tor Project's broker worked; null before the first poll.</summary>
    public bool? BrokerOk { get; init; }

    /// <summary>When a broker poll last worked.</summary>
    public DateTimeOffset? BrokerLastOk { get; init; }

    /// <summary>
    /// Several name lookups in a row on this PC gave only addresses that lead nowhere for the broker (<c>sgc_snowflake_broker_name_blocked</c>). False says nothing: the
    /// proxy does not know, or is from before the line.
    /// </summary>
    public bool BrokerNameBlocked { get; init; }

    /// <summary>Whether the Snowflake bridge answered the last check; null before the first check.</summary>
    public bool? BridgeOk { get; init; }

    /// <summary>When the proxy checks the bridge again after a failure.</summary>
    public DateTimeOffset? BridgeRetryAt { get; init; }

    /// <summary>Traffic relayed today (local time), in KB, both ways together, with the people helped and with Tor.</summary>
    public long DayKB { get; init; }

    /// <summary>Traffic relayed in this cap period, in KB, both ways together, with the people helped and with Tor.</summary>
    public long PeriodKB { get; init; }

    /// <summary>Client connections that ended today (local time).</summary>
    public long DayConnections { get; init; }

    /// <summary>Client connections that ended in this cap period.</summary>
    public long PeriodConnections { get; init; }

    /// <summary>When this cap period started.</summary>
    public DateTimeOffset? PeriodStart { get; init; }

    /// <summary>
    /// When the proxy's totals were first made (<c>sgc_snowflake_totals_since_seconds</c>). Nothing was counted before then, unless the PC's clock was ahead.
    /// Null when the page has no such line, as with older proxies.
    /// </summary>
    public DateTimeOffset? TotalsSince { get; init; }

    /// <summary>The data cap for a period, in and out together, in KB; 0 for none.</summary>
    public long CapKB { get; init; }

    /// <summary>
    /// The speed limit the program holds now, in megabits a second, 0 for none (<c>sgc_snowflake_rate_limit_mbit</c>).
    /// Null when the page has no such line: an earlier program, which holds none itself.
    /// </summary>
    public int? RateMbit { get; init; }

    /// <summary>Proxy runs started since the host started.</summary>
    public long Starts { get; init; }

    /// <summary>
    /// Connections that have ended, by country, from the proxy library's counter (<c>tor_snowflake_proxy_connections_total{country}</c>).
    /// The counter is in memory and restarts at zero with the proxy, so it is not the month's total. "??" means the country is unknown.
    /// </summary>
    public IReadOnlyList<CountryCount> Countries { get; init; } = [];

    /// <summary>The host's version, from sgc_snowflake_info; empty if absent.</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>
    /// Finished months, newest first, at most <see cref="PuddleJumper.Core.PastMonths.Most"/> (<c>sgc_snowflake_past_month_kb</c> and <c>sgc_snowflake_past_month_connections</c>).
    /// Empty until the first month ends, and for older proxies.
    /// </summary>
    public IReadOnlyList<PastMonth> PastMonths { get; init; } = [];

    /// <summary>
    /// Days the proxy has a count for, oldest first; <see cref="PuddleJumper.Core.PastDays.Chart"/> picks the ones a chart shows (<c>sgc_snowflake_past_day_kb</c> and <c>sgc_snowflake_past_day_connections</c>).
    /// A day on which nothing was shared is not among them. Empty for older proxies.
    /// </summary>
    public IReadOnlyList<PastDay> PastDays { get; init; } = [];

    /// <summary>What Windows last said about how this PC's connection is charged, or <see cref="ConnectionCost.NotReported"/> when the page does not say.</summary>
    public ConnectionCost ConnectionCost { get; init; }

    /// <summary>SHA-256 of the settings file the host last read and accepted (64 lowercase hex digits). Empty when the page has none.</summary>
    public string SettingsSha256 { get; init; } = string.Empty;
}

/// <summary>
/// Reads the Snowflake host's metrics page (127.0.0.1 only, Prometheus text) as a <see cref="SnowflakeReading"/>.
/// Only sgc_snowflake_* series are read; a page without sgc_snowflake_state is not the host's.
/// </summary>
public static partial class SnowflakeMetrics
{
    /// <summary>Said when the page is not the Snowflake host's.</summary>
    public const string NotHostMessage = "the metrics port has no sgc_snowflake_state, so it is not SGC Labs' Snowflake host";

    /// <summary>The page as a reading.</summary>
    /// <exception cref="FormatException">The page is not the Snowflake host's.</exception>
    public static SnowflakeReading Parse(string? text)
    {
        if (!TryParse(text, out SnowflakeReading? reading)) { throw new FormatException(NotHostMessage); }
        return reading!;
    }

    /// <summary>The page as a reading, or false when it is not the Snowflake host's.</summary>
    public static bool TryParse(string? text, out SnowflakeReading? reading)
    {
        reading = null;
        if (string.IsNullOrEmpty(text)) { return false; }
        ProxyState? state = null;
        Dictionary<string, double> plain = new(StringComparer.Ordinal);
        Dictionary<string, long> countries = new(StringComparer.Ordinal);
        Dictionary<(DateOnly From, DateOnly To), (double In, double Out, double Connections)> past = [];
        Dictionary<DateOnly, (double KB, double Connections)> pastDays = [];
        double dayIn = 0, dayOut = 0, periodIn = 0, periodOut = 0;
        string nat = "unknown", version = string.Empty, settingsSha = string.Empty;
        ConnectionCost cost = ConnectionCost.NotReported;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') { continue; }
            bool country = line.StartsWith(CountryCounter, StringComparison.Ordinal);
            if (!country && !line.StartsWith("sgc_snowflake_", StringComparison.Ordinal)) { continue; }
            if (!TrySplit(line, out string name, out Dictionary<string, string> labels, out double value)) { continue; }
            if (country)
            {
                // the library's counter of ended connections by country: one line each, the label a two-character code (anything else is skipped)
                if (name == CountryCounter && value >= 1 && labels.TryGetValue("country", out string? code) && CountryCode().IsMatch(code) && (countries.Count < MaxCountries || countries.ContainsKey(code.ToUpperInvariant())))
                {
                    string key = code.ToUpperInvariant();
                    countries[key] = countries.GetValueOrDefault(key) + Whole(value);
                }
                continue;
            }
            switch (name)
            {
                case "sgc_snowflake_state":
                    if (value >= 1 && labels.TryGetValue("state", out string? s)) { state = StateOf(s); }
                    break;
                case "sgc_snowflake_nat_type":
                    if (value >= 1 && labels.TryGetValue("type", out string? t)) { nat = t; }
                    break;
                case "sgc_snowflake_connection_cost":
                    if (value >= 1 && labels.TryGetValue("cost", out string? c)) { cost = CostOf(c); }
                    break;
                case "sgc_snowflake_settings":
                    if (value >= 1 && labels.TryGetValue("sha256", out string? sha) && Sha256Text().IsMatch(sha)) { settingsSha = sha; }
                    break;
                case "sgc_snowflake_info":
                    if (labels.TryGetValue("version", out string? v)) { version = v; }
                    break;
                case "sgc_snowflake_day_kb":
                    Add(labels, value, ref dayIn, ref dayOut);
                    break;
                case "sgc_snowflake_month_kb":
                    Add(labels, value, ref periodIn, ref periodOut);
                    break;
                case "sgc_snowflake_past_month_kb":
                    if (Days(labels) is { } kbDays)
                    {
                        (double pastIn, double pastOut, double ended) = past.GetValueOrDefault(kbDays);
                        Add(labels, value, ref pastIn, ref pastOut);
                        past[kbDays] = (pastIn, pastOut, ended);
                    }
                    break;
                case "sgc_snowflake_past_month_connections":
                    if (Days(labels) is { } days) { past[days] = past.GetValueOrDefault(days) with { Connections = value }; }
                    break;
                case "sgc_snowflake_past_day_kb":
                    if (Date(labels, "day") is { } kbDay) { pastDays[kbDay] = pastDays.GetValueOrDefault(kbDay) with { KB = value }; }
                    break;
                case "sgc_snowflake_past_day_connections":
                    if (Date(labels, "day") is { } day) { pastDays[day] = pastDays.GetValueOrDefault(day) with { Connections = value }; }
                    break;
                default:
                    plain[name] = value;
                    break;
            }
        }
        if (state is null) { return false; }
        reading = new SnowflakeReading
        {
            State = state.Value,
            ClientsNow = Whole(plain, "sgc_snowflake_clients"),
            UnopenedInARow = Whole(plain, "sgc_snowflake_unopened_in_a_row"),
            NatType = nat,
            BrokerOk = Flag(plain, "sgc_snowflake_broker_ok"),
            BrokerLastOk = Time(plain, "sgc_snowflake_broker_last_ok_seconds"),
            BrokerNameBlocked = Flag(plain, "sgc_snowflake_broker_name_blocked") == true,
            BridgeOk = Flag(plain, "sgc_snowflake_bridge_ok"),
            BridgeRetryAt = Time(plain, "sgc_snowflake_bridge_retry_at_seconds"),
            DayKB = Whole(dayIn + dayOut),
            PeriodKB = Whole(periodIn + periodOut),
            DayConnections = Whole(plain, "sgc_snowflake_day_connections"),
            PeriodConnections = Whole(plain, "sgc_snowflake_month_connections"),
            PeriodStart = Time(plain, "sgc_snowflake_period_start_seconds"),
            TotalsSince = Time(plain, "sgc_snowflake_totals_since_seconds"),
            CapKB = Whole(plain, "sgc_snowflake_cap_kb"),
            RateMbit = plain.TryGetValue("sgc_snowflake_rate_limit_mbit", out double rate) && rate >= 0 && rate <= SnowflakeProxy.MaxMbit && rate == Math.Floor(rate) ? (int)rate : null,
            Starts = Whole(plain, "sgc_snowflake_proxy_starts"),
            Countries = [.. countries.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => new CountryCount(c.Key, c.Value))],
            Version = version,
            SettingsSha256 = settingsSha,
            ConnectionCost = cost,
            PastMonths = [.. past.OrderByDescending(m => m.Key.To).ThenByDescending(m => m.Key.From).Take(Core.PastMonths.Most)
                .Select(m => new PastMonth(m.Key.From, m.Key.To, Whole(m.Value.In + m.Value.Out), Whole(m.Value.Connections)))],
            PastDays = [.. pastDays.OrderBy(d => d.Key).Select(d => new PastDay(d.Key, Whole(d.Value.KB), Whole(d.Value.Connections)))],
        };
        return true;
    }

    private static ProxyState StateOf(string name) => name switch
    {
        "starting" => ProxyState.Starting,
        "running" => ProxyState.Running,
        "paused_user" => ProxyState.PausedByUser,
        "paused_battery" => ProxyState.PausedOnBattery,
        "paused_metered" => ProxyState.PausedOnMetered,
        "paused_cap" => ProxyState.PausedByCap,
        "paused_totals" => ProxyState.PausedForLostTotals,
        "paused_unsaved" => ProxyState.PausedUntilSaved,
        "off" => ProxyState.Off,
        "error" => ProxyState.Error,
        _ => ProxyState.Unknown,
    };

    private static ConnectionCost CostOf(string name) => name switch
    {
        "unchecked" => ConnectionCost.NotChecked,
        "unmetered" => ConnectionCost.Unmetered,
        "metered" => ConnectionCost.Metered,
        "no_network" => ConnectionCost.NoNetwork,
        _ => ConnectionCost.Unknown,   // "unknown", or an answer this version does not know: not metered, as the proxy treats it
    };

    /// <summary>The days a line about a month that is over is for, or null when they are not two days in order.</summary>
    private static (DateOnly From, DateOnly To)? Days(Dictionary<string, string> labels) =>
        Date(labels, "from") is { } first && Date(labels, "to") is { } last && first <= last ? (first, last) : null;

    /// <summary>The day in a label, or null when it is missing or is not one.</summary>
    private static DateOnly? Date(Dictionary<string, string> labels, string name) =>
        labels.TryGetValue(name, out string? text) && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day) ? day : null;

    private static void Add(Dictionary<string, string> labels, double value, ref double inKb, ref double outKb)
    {
        if (!labels.TryGetValue("dir", out string? dir)) { return; }
        if (dir == "in") { inKb = Math.Max(0, value); }
        else if (dir == "out") { outKb = Math.Max(0, value); }
    }

    private static long Whole(double v) => v <= 0 ? 0 : v >= long.MaxValue ? long.MaxValue : (long)v;

    private static long Whole(Dictionary<string, double> values, string name) =>
        values.TryGetValue(name, out double v) ? (v <= 0 ? 0 : v >= long.MaxValue ? long.MaxValue : (long)v) : 0;

    private static bool? Flag(Dictionary<string, double> values, string name) =>
        values.TryGetValue(name, out double v) ? v switch { >= 1 => true, 0 => false, _ => null } : null;

    private static DateTimeOffset? Time(Dictionary<string, double> values, string name) =>
        values.TryGetValue(name, out double v) && v > 0 && v < 253402300799 ? DateTimeOffset.FromUnixTimeSeconds((long)v) : null;

    /// <summary>name{label="value",...} number, or name number. Anything else is skipped.</summary>
    [GeneratedRegex(@"^[0-9a-f]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Text();

    /// <summary>The proxy library's counter of ended connections, with one line per country.</summary>
    private const string CountryCounter = "tor_snowflake_proxy_connections_total";

    /// <summary>The most countries read from one page (there are fewer than 300 codes; a page with more is not the proxy's).</summary>
    private const int MaxCountries = 300;

    [GeneratedRegex(@"^[A-Za-z0-9?]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountryCode();

    private static bool TrySplit(string line, out string name, out Dictionary<string, string> labels, out double value)
    {
        name = string.Empty;
        labels = new Dictionary<string, string>(StringComparer.Ordinal);
        value = 0;
        int i = 0;
        while (i < line.Length && line[i] != '{' && line[i] != ' ') { i++; }
        name = line[..i];
        if (i < line.Length && line[i] == '{')
        {
            i++;
            while (i < line.Length && line[i] != '}')
            {
                int eq = line.IndexOf('=', i);
                if (eq < 0 || eq + 1 >= line.Length || line[eq + 1] != '"') { return false; }
                string key = line[i..eq].Trim(' ', ',');
                System.Text.StringBuilder text = new();
                int j = eq + 2;
                for (; j < line.Length && line[j] != '"'; j++)
                {
                    if (line[j] == '\\' && j + 1 < line.Length)
                    {
                        j++;
                        text.Append(line[j] == 'n' ? '\n' : line[j]);
                    }
                    else { text.Append(line[j]); }
                }
                if (j >= line.Length) { return false; }
                labels[key] = text.ToString();
                i = j + 1;
                while (i < line.Length && (line[i] == ',' || line[i] == ' ')) { i++; }
            }
            if (i >= line.Length) { return false; }
            i++;   // the closing brace
        }
        string rest = line[i..].Trim();
        int space = rest.IndexOf(' ', StringComparison.Ordinal);
        string number = space < 0 ? rest : rest[..space];   // a timestamp may follow
        return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }
}
