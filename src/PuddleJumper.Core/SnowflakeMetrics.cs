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

    /// <summary>Not yet polling for people to help.</summary>
    Starting,

    /// <summary>Polling the broker and helping whoever is sent.</summary>
    Running,

    PausedByUser,

    PausedOnBattery,

    /// <summary>Goes on a minute after Windows stops reporting a metered connection.</summary>
    PausedOnMetered,

    /// <summary>The data cap for this period is used.</summary>
    PausedByCap,

    /// <summary>A data limit is set and how much of it is used was lost. Only the person's start ends it.</summary>
    PausedForLostTotals,

    /// <summary>A data limit is set and the totals cannot be saved. It goes on by itself once they can be.</summary>
    PausedUntilSaved,

    /// <summary>Switched off in its settings.</summary>
    Off,

    /// <summary>The proxy library failed.</summary>
    Error,
}

/// <summary>
/// What Windows last told the proxy about how this PC's connection is charged (<c>sgc_snowflake_connection_cost</c>). The proxy asks only
/// while pausing on metered connections is on.
/// </summary>
public enum ConnectionCost
{
    /// <summary>A proxy program from before the setting, which would also refuse a settings file that has it.</summary>
    NotReported,

    /// <summary>The setting is off.</summary>
    NotChecked,

    Unmetered,

    /// <summary>Charged by the amount used, with a data limit, or roaming.</summary>
    Metered,

    NoNetwork,

    /// <summary>Windows does not say: sharing carries on as if it were not metered.</summary>
    Unknown,
}

/// <summary>Which kinds of visitor the network suits, from the NAT type (<c>docs\proxy-host-facts.md</c>).</summary>
public enum NetworkReach
{
    /// <summary>The check has not run or did not finish, or gave a type this version does not know.</summary>
    NotKnown,

    EveryKind,

    FewerKinds,
}

/// <summary>One reading of the Snowflake host's local metrics page. A time is null when the host has none.</summary>
public sealed record SnowflakeReading
{
    public ProxyState State { get; init; }

    public long ClientsNow { get; init; }

    /// <summary>The person's stop as kept on file, while paused by it; null when it could not be read.</summary>
    public StopFound? Stop { get; init; }

    /// <summary>
    /// People matched with this proxy whose connection did not open, since the last one that did (<c>sgc_snowflake_unopened_in_a_row</c>).
    /// 0 when the proxy does not report it.
    /// </summary>
    public long UnopenedInARow { get; init; }

    /// <summary>As the proxy library names it: "open", "moderate" or "strict", or the older "unrestricted" and "restricted".</summary>
    public string NatType { get; init; } = "unknown";

    public NetworkReach Reach => NatType switch
    {
        "open" or "unrestricted" => NetworkReach.EveryKind,
        "moderate" or "strict" or "restricted" => NetworkReach.FewerKinds,
        _ => NetworkReach.NotKnown,
    };

    /// <summary>Whether the last poll of the Tor Project's broker worked; null before the first.</summary>
    public bool? BrokerOk { get; init; }

    public DateTimeOffset? BrokerLastOk { get; init; }

    /// <summary>
    /// Several name lookups in a row gave only addresses that lead nowhere for the broker (<c>sgc_snowflake_broker_name_blocked</c>). False
    /// says nothing: the proxy may not know, or be from before the line.
    /// </summary>
    public bool BrokerNameBlocked { get; init; }

    /// <summary>Whether the Snowflake bridge answered the last check; null before the first check.</summary>
    public bool? BridgeOk { get; init; }

    public DateTimeOffset? BridgeRetryAt { get; init; }

    /// <summary>Traffic relayed today (local time), both ways together, with the people helped and with Tor.</summary>
    public long DayKB { get; init; }

    /// <summary>The same for this cap period.</summary>
    public long PeriodKB { get; init; }

    /// <summary>Client connections that ended today (local time).</summary>
    public long DayConnections { get; init; }

    /// <summary>The same for this cap period.</summary>
    public long PeriodConnections { get; init; }

    public DateTimeOffset? PeriodStart { get; init; }

    /// <summary>
    /// When the totals were first made (<c>sgc_snowflake_totals_since_seconds</c>). Nothing was counted before then, unless the PC's clock
    /// was ahead. Null with older proxies.
    /// </summary>
    public DateTimeOffset? TotalsSince { get; init; }

    /// <summary>For a period, in and out together; 0 for none.</summary>
    public long CapKB { get; init; }

    /// <summary>
    /// The speed limit the program holds now, 0 for none (<c>sgc_snowflake_rate_limit_mbit</c>). Null for an earlier program, which holds
    /// none itself.
    /// </summary>
    public int? RateMbit { get; init; }

    /// <summary>Proxy runs since the host started.</summary>
    public long Starts { get; init; }

    /// <summary>
    /// Connections that have ended, by country; "??" is an unknown one. The counter restarts at zero with the proxy, so it is not the
    /// month's total.
    /// </summary>
    public IReadOnlyList<CountryCount> Countries { get; init; } = [];

    /// <summary>The host's, from sgc_snowflake_info; empty if absent.</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>
    /// Finished months, newest first, at most <see cref="PuddleJumper.Core.PastMonths.Most"/>. Empty until the first month ends, and for
    /// older proxies.
    /// </summary>
    public IReadOnlyList<PastMonth> PastMonths { get; init; } = [];

    /// <summary>Oldest first. A day on which nothing was shared is not among them. Empty for older proxies.</summary>
    public IReadOnlyList<PastDay> PastDays { get; init; } = [];

    public ConnectionCost ConnectionCost { get; init; }

    /// <summary>Of the settings file the host last read and accepted, as 64 lowercase hex digits. Empty when the page has none.</summary>
    public string SettingsSha256 { get; init; } = string.Empty;
}

/// <summary>
/// Reads the Snowflake host's metrics page (127.0.0.1 only, Prometheus text). A page without sgc_snowflake_state is not the host's.
/// </summary>
public static partial class SnowflakeMetrics
{
    public const string NotHostMessage = "the metrics port has no sgc_snowflake_state, so it is not SGC Labs' Snowflake host";

    /// <exception cref="FormatException">The page is not the Snowflake host's.</exception>
    public static SnowflakeReading Parse(string? text)
    {
        if (!TryParse(text, out SnowflakeReading? reading)) { throw new FormatException(NotHostMessage); }
        return reading!;
    }

    /// <summary>False when the page is not the Snowflake host's.</summary>
    public static bool TryParse(string? text, out SnowflakeReading? reading)
    {
        reading = null;
        if (string.IsNullOrEmpty(text)) { return false; }
        Page page = new();
        foreach (string line in text.Split('\n').Select(raw => raw.Trim()))
        {
            if (line.Length == 0 || line[0] == '#') { continue; }
            bool country = line.StartsWith(CountryCounter, StringComparison.Ordinal);
            if (!country && !line.StartsWith("sgc_snowflake_", StringComparison.Ordinal)) { continue; }
            if (!TrySplit(line, out string name, out Dictionary<string, string> labels, out double value)) { continue; }
            if (!country) { page.Take(name, labels, value); }
            else if (name == CountryCounter) { page.TakeCountry(labels, value); }
        }
        reading = page.Reading();
        return reading is not null;
    }

    /// <summary>The page's lines as they are read, one by one.</summary>
    private sealed class Page
    {
        private readonly Dictionary<string, double> _plain = new(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _countries = new(StringComparer.Ordinal);
        private readonly Dictionary<(DateOnly From, DateOnly To), (double In, double Out, double Connections)> _months = [];
        private readonly Dictionary<DateOnly, (double KB, double Connections)> _days = [];
        private ProxyState? _state;
        private double _dayIn, _dayOut, _periodIn, _periodOut;
        private string _nat = "unknown", _version = string.Empty, _settingsSha = string.Empty;
        private ConnectionCost _cost = ConnectionCost.NotReported;

        /// <summary>One line for each country; a label that is no two-character code is skipped.</summary>
        public void TakeCountry(Dictionary<string, string> labels, double value)
        {
            if (value < 1 || !labels.TryGetValue("country", out string? code) || !CountryCode().IsMatch(code)) { return; }
            string key = code.ToUpperInvariant();
            if (_countries.Count >= MaxCountries && !_countries.ContainsKey(key)) { return; }
            _countries[key] = _countries.GetValueOrDefault(key) + Whole(value);
        }

        public void Take(string name, Dictionary<string, string> labels, double value)
        {
            switch (name)
            {
                case "sgc_snowflake_state":
                    if (value >= 1 && labels.TryGetValue("state", out string? s)) { _state = StateOf(s); }
                    break;
                case "sgc_snowflake_nat_type":
                    if (value >= 1 && labels.TryGetValue("type", out string? t)) { _nat = t; }
                    break;
                case "sgc_snowflake_connection_cost":
                    if (value >= 1 && labels.TryGetValue("cost", out string? c)) { _cost = CostOf(c); }
                    break;
                case "sgc_snowflake_settings":
                    if (value >= 1 && labels.TryGetValue("sha256", out string? sha) && Sha256Text().IsMatch(sha)) { _settingsSha = sha; }
                    break;
                case "sgc_snowflake_info":
                    if (labels.TryGetValue("version", out string? v)) { _version = v; }
                    break;
                case "sgc_snowflake_day_kb":
                    Add(labels, value, ref _dayIn, ref _dayOut);
                    break;
                case "sgc_snowflake_month_kb":
                    Add(labels, value, ref _periodIn, ref _periodOut);
                    break;
                case "sgc_snowflake_past_month_kb":
                    if (Days(labels) is { } kbDays)
                    {
                        (double pastIn, double pastOut, double ended) = _months.GetValueOrDefault(kbDays);
                        Add(labels, value, ref pastIn, ref pastOut);
                        _months[kbDays] = (pastIn, pastOut, ended);
                    }
                    break;
                case "sgc_snowflake_past_month_connections":
                    if (Days(labels) is { } days) { _months[days] = _months.GetValueOrDefault(days) with { Connections = value }; }
                    break;
                case "sgc_snowflake_past_day_kb":
                    if (Date(labels, "day") is { } kbDay) { _days[kbDay] = _days.GetValueOrDefault(kbDay) with { KB = value }; }
                    break;
                case "sgc_snowflake_past_day_connections":
                    if (Date(labels, "day") is { } day) { _days[day] = _days.GetValueOrDefault(day) with { Connections = value }; }
                    break;
                default:
                    _plain[name] = value;
                    break;
            }
        }

        /// <summary>Null when no line gave the state: the page is not the host's.</summary>
        public SnowflakeReading? Reading() => _state is not { } state ? null : new SnowflakeReading
        {
            State = state,
            ClientsNow = Whole(_plain, "sgc_snowflake_clients"),
            UnopenedInARow = Whole(_plain, "sgc_snowflake_unopened_in_a_row"),
            NatType = _nat,
            BrokerOk = Flag(_plain, "sgc_snowflake_broker_ok"),
            BrokerLastOk = Time(_plain, "sgc_snowflake_broker_last_ok_seconds"),
            BrokerNameBlocked = Flag(_plain, "sgc_snowflake_broker_name_blocked") == true,
            BridgeOk = Flag(_plain, "sgc_snowflake_bridge_ok"),
            BridgeRetryAt = Time(_plain, "sgc_snowflake_bridge_retry_at_seconds"),
            DayKB = Whole(_dayIn + _dayOut),
            PeriodKB = Whole(_periodIn + _periodOut),
            DayConnections = Whole(_plain, "sgc_snowflake_day_connections"),
            PeriodConnections = Whole(_plain, "sgc_snowflake_month_connections"),
            PeriodStart = Time(_plain, "sgc_snowflake_period_start_seconds"),
            TotalsSince = Time(_plain, "sgc_snowflake_totals_since_seconds"),
            CapKB = Whole(_plain, "sgc_snowflake_cap_kb"),
            RateMbit = _plain.TryGetValue("sgc_snowflake_rate_limit_mbit", out double rate) && rate >= 0 && rate <= SnowflakeProxy.MaxMbit && rate == Math.Floor(rate) ? (int)rate : null,
            Starts = Whole(_plain, "sgc_snowflake_proxy_starts"),
            Countries = [.. _countries.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => new CountryCount(c.Key, c.Value))],
            Version = _version,
            SettingsSha256 = _settingsSha,
            ConnectionCost = _cost,
            PastMonths = [.. _months.OrderByDescending(m => m.Key.To).ThenByDescending(m => m.Key.From).Take(Core.PastMonths.Most)
                .Select(m => new PastMonth(m.Key.From, m.Key.To, Whole(m.Value.In + m.Value.Out), Whole(m.Value.Connections)))],
            PastDays = [.. _days.OrderBy(d => d.Key).Select(d => new PastDay(d.Key, Whole(d.Value.KB), Whole(d.Value.Connections)))],
        };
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

    /// <summary>The days of a finished month, or null when they are not two days in order.</summary>
    private static (DateOnly From, DateOnly To)? Days(Dictionary<string, string> labels) =>
        Date(labels, "from") is { } first && Date(labels, "to") is { } last && first <= last ? (first, last) : null;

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
        values.TryGetValue(name, out double v) ? Whole(v) : 0;

    private static bool? Flag(Dictionary<string, double> values, string name) =>
        values.TryGetValue(name, out double v) ? v switch { >= 1 => true, 0 => false, _ => null } : null;

    private static DateTimeOffset? Time(Dictionary<string, double> values, string name) =>
        values.TryGetValue(name, out double v) && v > 0 && v < 253402300799 ? DateTimeOffset.FromUnixTimeSeconds((long)v) : null;

    [GeneratedRegex(@"^[0-9a-f]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Text();

    /// <summary>The proxy library's counter of ended connections.</summary>
    private const string CountryCounter = "tor_snowflake_proxy_connections_total";

    /// <summary>There are fewer than 300 codes: a page with more is not the proxy's.</summary>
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
