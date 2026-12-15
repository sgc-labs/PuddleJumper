// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace PuddleJumper.Core;

/// <summary>
/// What the settings window holds while the person edits: the proxy's settings as choices a beginner understands (a limit on people at
/// once, a monthly limit, battery, a metered connection), what is wrong with them in a plain sentence, and exactly the settings that changed, ready for the
/// elevated helper's <c>snowflake-settings</c>.
/// </summary>
public sealed class SnowflakeSettingsForm
{
    private readonly SnowflakeSettings _original;
    private readonly int _originalSpeed;

    /// <summary>The form for the settings now in use.</summary>
    public SnowflakeSettingsForm(SnowflakeSettings original, int speedMbit = 0)
    {
        ArgumentNullException.ThrowIfNull(original);
        _original = original;
        _originalSpeed = Math.Max(0, speedMbit);
        LimitSpeed = _originalSpeed > 0;
        SpeedMbit = _originalSpeed > 0 ? _originalSpeed : 10;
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
    /// Whether the monthly amount is spread across the month (issue sgc-labs/Chappaai#204): it also stops for the rest of the day once the day has used a
    /// thirtieth of it (<see cref="DailyShareText"/>). Off unless chosen; only matters with the monthly limit on.
    /// </summary>
    public bool SpreadMonth { get; set; }

    /// <summary>
    /// What a day's share of a monthly amount is, as the person reads it ("about 3.3 GB a day", or in MB below 1 GB), or an empty string when
    /// there is no amount to share. It is the number the proxy stops at, rounded to read: the proxy takes a thirtieth rounded down.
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

    /// <summary>Whether it pauses while Windows says this PC's connection is metered (issue #23).</summary>
    public bool PauseOnMetered { get; set; }

    /// <summary>Whether the proxy's log and crash log, and the helper's support log, are kept (issue sgc-labs/Chappaai#202); on unless the person turns it off.</summary>
    public bool KeepLogs { get; set; }

    /// <summary>True when the logs kept so far are to be deleted with this save (only ever while <see cref="KeepLogs"/> is off).</summary>
    public bool DeleteKept { get; set; }

    /// <summary>True when this save turns logs off where they are on now: the moment to offer to delete what is kept.</summary>
    public bool TurnsLogsOff => !KeepLogs && _original.KeepLogs;

    /// <summary>A sentence on what is wrong with the choices, or null when they can be saved.</summary>
    public string? Problem =>
        LimitPeople && People is < 1 or > 200 ? "Type a number from 1 to 200, or turn the limit off."
        : LimitMonth && MonthGB is < 1 or > 999999 ? "Type an amount from 1 to 999999 GB, or turn the limit off."
        : LimitMonth && MonthStartsOnDay is < 1 or > 28 ? "Type a day from 1 to 28 for the month to start on."   // only while its box can be edited
        : LimitSpeed && SpeedMbit is < 1 or > SnowflakeProxy.MostMbit ? "Type a speed from 1 to 10000 megabits a second, or turn the limit off."
        : null;

    /// <summary>Only the settings that differ from the ones in use, in the helper's argument names; null when nothing differs or the choices have a problem.</summary>
    public IReadOnlyDictionary<string, JsonElement>? Changes()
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
    /// A sentence to show before saving when the change would disconnect people using the proxy now, or null. Only a lower limit on people at once does
    /// (issue #51): the proxy fixes its limit when it starts, so a new limit needs a restart, which drops everyone; the host restarts at once for a lower
    /// one and waits for the first moment nobody is connected for a higher one, or for no limit, so a raise disconnects nobody who is connected and asks nothing
    /// (Settings' note under the setting says that sharing then stops for at least 3 minutes while it starts again).
    /// "Lower" is against the saved setting, which is the limit in force unless a raise is still waiting for that quiet moment: lowering it again
    /// before then, to a number still above the one in force, is warned of here but drops nobody (the warning overstates, never understates).
    /// </summary>
    public string? Warning => LowersPeopleLimit
        ? "Lowering how many people can use it at once moves anyone using it now to another volunteer. It starts helping again after at least 3 minutes."
        : null;

    /// <summary>True when the change saves a smaller limit on people at once than the saved one (a limit where there was none counts as smaller).</summary>
    public bool LowersPeopleLimit => Changes() is { } c && c.ContainsKey("capacity") && SmallerLimit(LimitPeople ? People : 0, _original.Capacity);

    /// <summary>Whether a limit of <paramref name="next"/> people lets fewer in than <paramref name="saved"/> (0 is no limit); the host's own test is the same (<c>smallerLimit</c>, host.go).</summary>
    private static bool SmallerLimit(int next, int saved) => next != 0 && (saved == 0 || next < saved);
}
