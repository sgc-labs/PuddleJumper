// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace PuddleJumper.Core;

/// <summary>
/// Holds the proxy settings while the person edits them, as plain choices (people at once, monthly limit, battery, metered connection).
/// Reports a plain-sentence problem and the settings that changed, for the helper's <c>snowflake-settings</c>.
/// </summary>
public sealed class SnowflakeSettingsForm
{
    private readonly SnowflakeSettings _original;
    private int _originalSpeed;

    /// <summary>The form for the settings now in use.</summary>
    public SnowflakeSettingsForm(SnowflakeSettings original, int speedMbit = 0)
    {
        ArgumentNullException.ThrowIfNull(original);
        _original = original;
        SpeedWas(speedMbit);
        LimitPeople = original.Capacity > 0;
        People = original.Capacity > 0 ? original.Capacity : 10;
        LimitMonth = original.CapGB > 0;
        MonthGB = original.CapGB > 0 ? original.CapGB : 100;
        MonthStartsOnDay = original.CapDay;
        SpreadMonth = original.CapSpread;
        PauseOnBattery = original.PauseOnBattery;
        PauseOnMetered = original.PauseOnMetered;
        KeepLogs = original.KeepLogs;
    }

    /// <summary>Takes the speed limit in force once it is known, when the window did not wait for it to open.</summary>
    /// <param name="speedMbit">In megabits a second; 0 for none.</param>
    public void SpeedWas(int speedMbit)
    {
        _originalSpeed = Math.Max(0, speedMbit);
        LimitSpeed = _originalSpeed > 0;
        SpeedMbit = _originalSpeed > 0 ? _originalSpeed : 10;
    }

    /// <summary>Whether the number of people at once is limited (off means no limit).</summary>
    public bool LimitPeople { get; set; }

    /// <summary>How many people may use the proxy at once, from 1 to 200 (when limited).</summary>
    public int People { get; set; }

    /// <summary>Whether a monthly amount of data is the most it may use.</summary>
    public bool LimitMonth { get; set; }

    /// <summary>The monthly amount, in GB (when limited).</summary>
    public int MonthGB { get; set; }

    /// <summary>The day of the month the allowance starts again, from 1 to 28.</summary>
    public int MonthStartsOnDay { get; set; }

    /// <summary>
    /// Spreads the monthly amount over the month: sharing also stops for the rest of the day once the day has used a thirtieth of it
    /// (<see cref="DailyShareText"/>). Off by default; only matters with the monthly limit on.
    /// </summary>
    public bool SpreadMonth { get; set; }

    /// <summary>
    /// Reads a day's share of a monthly amount as text, such as "about 3.3 GB a day" (MB below 1 GB), or empty when there is no amount.
    /// It is rounded to read; the proxy itself rounds a thirtieth down.
    /// </summary>
    public static string DailyShareText(int monthGB)
    {
        long kb = SnowflakeSettings.DailyShareKB(monthGB);
        if (kb <= 0) { return string.Empty; }
        return kb >= 1_000_000
            ? string.Create(System.Globalization.CultureInfo.CurrentCulture, $"about {kb / 1_000_000.0:0.#} GB a day")
            : string.Create(System.Globalization.CultureInfo.CurrentCulture, $"about {Math.Max(1, (long)Math.Round(kb / 1000.0))} MB a day");
    }

    /// <summary>Whether the most it may send is limited (off means no limit).</summary>
    public bool LimitSpeed { get; set; }

    /// <summary>The most it may send, in megabits a second, from 1 to 10000 (when limited).</summary>
    public int SpeedMbit { get; set; }

    /// <summary>Whether it pauses while the PC runs on battery.</summary>
    public bool PauseOnBattery { get; set; }

    /// <summary>Whether it pauses while Windows reports the connection as metered.</summary>
    public bool PauseOnMetered { get; set; }

    /// <summary>Whether the proxy's log, crash log and the helper's support log are kept. On unless the person turns it off.</summary>
    public bool KeepLogs { get; set; }

    /// <summary>True when the logs kept so far are to be deleted with this save (only ever while <see cref="KeepLogs"/> is off).</summary>
    public bool DeleteKept { get; set; }

    /// <summary>True when this save turns logs off where they are on now: the moment to offer to delete what is kept.</summary>
    public bool TurnsLogsOff => !KeepLogs && _original.KeepLogs;

    /// <summary>
    /// True while sharing waits for a save after a settings reset. The save then sends every setting, changed or not, and says that it is that save
    /// (<see cref="SnowflakeSettingsChange.AfterResetArgument"/>): the settings the person was shown are the ones that end the wait.
    /// </summary>
    public bool AfterReset { get; set; }

    /// <summary>
    /// True after a save that was not wholly put back: the sharing program may hold settings the file no longer has, so a save is sent even when nothing differs,
    /// and the helper compares the two.
    /// </summary>
    public bool SendsAlways { get; set; }

    /// <summary>Whether a save after a reset sends the metered choice: only to a sharing program that reads it.</summary>
    public bool SendsMetered { get; set; } = true;

    /// <summary>Whether a save after a reset sends the speed limit: only to a sharing program that reads it, and only when the limit in force could be read.</summary>
    public bool SendsSpeed { get; set; } = true;

    /// <summary>What is wrong with the number of people, or null. A number behind a switch that is off is never a problem, here and below.</summary>
    public string? PeopleProblem => LimitPeople && People is < 1 or > 200 ? "Type a number from 1 to 200." : null;

    /// <summary>What is wrong with the monthly amount, or null.</summary>
    public string? MonthProblem => LimitMonth && MonthGB is < 1 or > 999999 ? "Type a number from 1 to 999999." : null;

    /// <summary>What is wrong with the day the month starts on, or null.</summary>
    public string? DayProblem => LimitMonth && MonthStartsOnDay is < 1 or > 28 ? "Type a day from 1 to 28." : null;

    /// <summary>What is wrong with the speed limit, or null.</summary>
    public string? SpeedProblem => LimitSpeed && SpeedMbit is < 1 or > SnowflakeProxy.MaxMbit ? "Type a number from 1 to 10000." : null;

    /// <summary>The first thing that is wrong with the choices, or null when they can be saved.</summary>
    public string? Problem => PeopleProblem ?? MonthProblem ?? DayProblem ?? SpeedProblem;

    /// <summary>
    /// What a save sends, in the helper's argument names: only the settings that differ from the ones in use, or every one of them after a reset (<see cref="AfterReset"/>).
    /// With <see cref="SendsAlways"/> and nothing that differs, one as it is.
    /// Null when there is nothing to send or the choices have a problem.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement>? Changes()
    {
        IReadOnlyDictionary<string, JsonElement>? edits = Edits();
        if (Problem is not null) { return edits; }
        if (!AfterReset) { return edits ?? (SendsAlways ? new Dictionary<string, JsonElement> { ["capGB"] = JsonSerializer.SerializeToElement(_original.CapGB) } : null); }
        Dictionary<string, JsonElement> all = new()
        {
            [SnowflakeSettingsChange.AfterResetArgument] = JsonSerializer.SerializeToElement(true),
            ["capacity"] = JsonSerializer.SerializeToElement(LimitPeople ? People : 0),
            ["capGB"] = JsonSerializer.SerializeToElement(LimitMonth ? MonthGB : 0),
            ["capDay"] = JsonSerializer.SerializeToElement(LimitMonth ? MonthStartsOnDay : _original.CapDay),
            ["capSpread"] = JsonSerializer.SerializeToElement(LimitMonth ? SpreadMonth : _original.CapSpread),
            ["pauseOnBattery"] = JsonSerializer.SerializeToElement(PauseOnBattery),
            ["keepLogs"] = JsonSerializer.SerializeToElement(KeepLogs),
        };
        if (SendsMetered) { all["pauseOnMetered"] = JsonSerializer.SerializeToElement(PauseOnMetered); }
        if (SendsSpeed) { all["rateMbit"] = JsonSerializer.SerializeToElement(LimitSpeed ? SpeedMbit : 0); }
        if (edits is not null && edits.TryGetValue("deleteLogs", out JsonElement delete)) { all["deleteLogs"] = delete; }
        return all;
    }

    /// <summary>Only the settings that differ from the ones in use, in the helper's argument names; null when nothing differs or the choices have a problem.</summary>
    public IReadOnlyDictionary<string, JsonElement>? Edits()
    {
        if (Problem is not null) { return null; }
        Dictionary<string, JsonElement> changes = [];
        int capacity = LimitPeople ? People : 0;
        int gb = LimitMonth ? MonthGB : 0;
        if (capacity != _original.Capacity) { changes["capacity"] = JsonSerializer.SerializeToElement(capacity); }
        if (gb != _original.CapGB) { changes["capGB"] = JsonSerializer.SerializeToElement(gb); }
        int day = LimitMonth ? MonthStartsOnDay : _original.CapDay;   // with the monthly limit off its box is greyed out: what is in it is not a choice
        if (day != _original.CapDay) { changes["capDay"] = JsonSerializer.SerializeToElement(day); }
        bool spread = LimitMonth ? SpreadMonth : _original.CapSpread;   // like the day: with the limit off its box is greyed out, so it is not a choice
        if (spread != _original.CapSpread) { changes["capSpread"] = JsonSerializer.SerializeToElement(spread); }
        if (PauseOnBattery != _original.PauseOnBattery) { changes["pauseOnBattery"] = JsonSerializer.SerializeToElement(PauseOnBattery); }
        if (PauseOnMetered != _original.PauseOnMetered) { changes["pauseOnMetered"] = JsonSerializer.SerializeToElement(PauseOnMetered); }
        int speed = LimitSpeed ? SpeedMbit : 0;
        if (speed != _originalSpeed) { changes["rateMbit"] = JsonSerializer.SerializeToElement(speed); }
        if (KeepLogs != _original.KeepLogs) { changes["keepLogs"] = JsonSerializer.SerializeToElement(KeepLogs); }
        if (DeleteKept && !KeepLogs)
        {
            changes["keepLogs"] = JsonSerializer.SerializeToElement(false);   // the helper deletes only for a proxy that keeps none, and says so in the same request
            changes["deleteLogs"] = JsonSerializer.SerializeToElement(true);
        }
        return changes.Count == 0 ? null : changes;
    }

    /// <summary>
    /// A warning to show before saving when the change would disconnect people using the proxy now, or null.
    /// The proxy fixes its people-at-once limit when it starts, so a new limit needs a restart, which drops everyone
    /// and stops sharing for at least 3 minutes. The host restarts at once for a lower limit. For a higher limit or no limit
    /// it waits until nobody is connected, so a raise disconnects nobody and gets no warning.
    /// "Lower" compares with the saved setting, not the limit in force while a raise waits, so the warning may overstate but never understates.
    /// </summary>
    public string? Warning => LowersPeopleLimit
        ? "Anyone you are helping moves to another volunteer. Sharing can stop for at least 3 minutes."
        : null;

    /// <summary>True when the change saves a smaller limit on people at once than the saved one (a limit where there was none counts as smaller). Never after a reset: sharing is stopped, so nobody is moved.</summary>
    public bool LowersPeopleLimit => !AfterReset && Edits() is { } c && c.ContainsKey("capacity") && SmallerLimit(LimitPeople ? People : 0, _original.Capacity);

    /// <summary>Whether a limit of <paramref name="next"/> people lets fewer in than <paramref name="saved"/> (0 is no limit); the host's own test is the same (<c>smallerLimit</c>, host.go).</summary>
    private static bool SmallerLimit(int next, int saved) => next != 0 && (saved == 0 || next < saved);
}
