// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>The settings window's choices: what is shown, what is wrong, and exactly what changed.</summary>
public sealed class SnowflakeSettingsFormTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    [Fact]
    public void TheFormStartsAsTheSettingsInUse()
    {
        SnowflakeSettingsForm f = new(Now);
        Assert.True(f.LimitPeople);
        Assert.Equal(10, f.People);
        Assert.False(f.LimitMonth);
        Assert.Equal(1, f.MonthStartsOnDay);
        Assert.True(f.PauseOnBattery);
        Assert.Null(f.Problem);
        Assert.Null(f.Changes());
        Assert.Null(f.Warning);
    }

    [Fact]
    public void EveryMessageAboutANumberTellsThePersonWhatToTypeAndReadsLikeTheOthers()
    {
        // the four read as hints ("Type ..."), not as a fault the person caused
        SnowflakeSettingsForm people = new(Now) { People = 0 };
        SnowflakeSettingsForm month = new(Now) { LimitMonth = true, MonthGB = 0, MonthStartsOnDay = 1 };
        SnowflakeSettingsForm day = new(Now) { LimitMonth = true, MonthGB = 5, MonthStartsOnDay = 29 };
        SnowflakeSettingsForm speed = new(Now) { LimitSpeed = true, SpeedMbit = 0 };
        Assert.Equal("Type a number from 1 to 200.", people.Problem);
        Assert.Equal("Type a number from 1 to 999999.", month.Problem);
        Assert.Equal("Type a day from 1 to 28.", day.Problem);
        Assert.Equal("Type a number from 1 to 10000.", speed.Problem);
        // the sentence says the range the check holds, top included: a number over it is told the same, not "1 or more", which it already is
        Assert.Contains($"to {SnowflakeProxy.MaxMbit}.", speed.Problem, StringComparison.Ordinal);
        Assert.Equal(speed.Problem, new SnowflakeSettingsForm(Now) { LimitSpeed = true, SpeedMbit = SnowflakeProxy.MaxMbit + 1 }.Problem);
        Assert.Equal(month.Problem, new SnowflakeSettingsForm(Now) { LimitMonth = true, MonthGB = 1000000, MonthStartsOnDay = 1 }.Problem);
        Assert.Null(new SnowflakeSettingsForm(Now) { LimitSpeed = true, SpeedMbit = SnowflakeProxy.MaxMbit }.Problem);
        foreach (string? sentence in new[] { people.Problem, month.Problem, day.Problem, speed.Problem })
        {
            Assert.StartsWith("Type ", sentence, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LogsAreKeptAsTheyWereAndOnlyAChangeIsSent()
    {
        SnowflakeSettingsForm f = new(Now);
        Assert.True(f.KeepLogs);
        Assert.False(f.TurnsLogsOff);
        f.KeepLogs = false;
        Assert.True(f.TurnsLogsOff);
        IReadOnlyDictionary<string, JsonElement> off = f.Changes()!;
        Assert.False(off["keepLogs"].GetBoolean());
        Assert.False(off.ContainsKey("deleteLogs"));   // nothing is deleted unless the person said so
        f.KeepLogs = true;
        Assert.Null(f.Changes());
        SnowflakeSettingsForm already = new(Now with { KeepLogs = false });
        Assert.False(already.KeepLogs);
        Assert.False(already.TurnsLogsOff);   // already off: nothing to offer on a save
        Assert.Null(already.Changes());
    }

    [Fact]
    public void DeletingIsSentOnlyWithLogsOffEvenIfAlreadyOff()
    {
        SnowflakeSettingsForm f = new(Now) { KeepLogs = false, DeleteKept = true };
        IReadOnlyDictionary<string, JsonElement> c = f.Changes()!;
        Assert.False(c["keepLogs"].GetBoolean());
        Assert.True(c["deleteLogs"].GetBoolean());
        // logs already off and the person only asks for the old ones to go: still a request, with both words
        SnowflakeSettingsForm already = new(Now with { KeepLogs = false }) { DeleteKept = true };
        IReadOnlyDictionary<string, JsonElement> d = already.Changes()!;
        Assert.False(d["keepLogs"].GetBoolean());
        Assert.True(d["deleteLogs"].GetBoolean());
        // a form that keeps logs never asks for a deletion, whatever was set
        f.KeepLogs = true;
        Assert.Null(f.Changes());
    }

    [Fact]
    public void ASpeedIsSentOnlyWhenItChanges()
    {
        SnowflakeSettingsForm same = new(Now, 8);
        Assert.True(same.LimitSpeed);
        Assert.Equal(8, same.SpeedMbit);
        Assert.Null(same.Changes());
        same.SpeedMbit = 20;
        Assert.Equal(20, same.Changes()!["rateMbit"].GetInt32());
        same.LimitSpeed = false;
        Assert.Equal(0, same.Changes()!["rateMbit"].GetInt32());
        SnowflakeSettingsForm none = new(Now);
        Assert.False(none.LimitSpeed);
        Assert.Null(none.Changes());
        none.LimitSpeed = true;
        Assert.Equal(10, none.Changes()!["rateMbit"].GetInt32());
        none.SpeedMbit = 0;
        Assert.Contains("to 10000", none.Problem, StringComparison.Ordinal);   // the speed's range, not another box's
        none.SpeedMbit = 10001;
        Assert.NotNull(none.Problem);
        Assert.Null(none.Changes());
    }

    [Fact]
    public void NoLimitOnPeopleIsZero()
    {
        SnowflakeSettingsForm f = new(Now with { Capacity = 0 });
        Assert.False(f.LimitPeople);
        Assert.Null(f.Changes());   // the number shown behind an off switch is not a change
        f.LimitPeople = true;
        Assert.Equal(10, f.Changes()!["capacity"].GetInt32());
        f = new SnowflakeSettingsForm(Now) { LimitPeople = false };
        Assert.Equal(0, f.Changes()!["capacity"].GetInt32());
    }

    [Fact]
    public void OnlyWhatChangedIsSent()
    {
        SnowflakeSettingsForm f = new(Now) { LimitMonth = true, MonthGB = 50, MonthStartsOnDay = 15, PauseOnBattery = false };
        IReadOnlyDictionary<string, JsonElement> c = f.Changes()!;
        Assert.Equal(["capDay", "capGB", "pauseOnBattery"], c.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((50, 15, false), (c["capGB"].GetInt32(), c["capDay"].GetInt32(), c["pauseOnBattery"].GetBoolean()));
    }

    [Fact]
    public void SpreadingIsOffUntilChosenAndSentOnChange()
    {
        SnowflakeSettingsForm f = new(Now);
        Assert.False(f.SpreadMonth);
        f.LimitMonth = true;
        f.MonthGB = 30;
        f.SpreadMonth = true;
        IReadOnlyDictionary<string, JsonElement> c = f.Changes()!;
        Assert.Equal(["capGB", "capSpread"], c.Keys.Order(StringComparer.Ordinal));
        Assert.True(c["capSpread"].GetBoolean());
        SnowflakeSettingsForm same = new(Now with { CapGB = 30, CapSpread = true });
        Assert.True(same.SpreadMonth);
        Assert.Null(same.Changes());
        same.SpreadMonth = false;
        Assert.False(same.Changes()!["capSpread"].GetBoolean());
        same.SpreadMonth = true;
        same.MonthGB = 60;   // a new amount keeps the choice, and sends only the amount
        Assert.Equal(["capGB"], same.Changes()!.Keys);
    }

    [Fact]
    public void WithTheMonthlyLimitOffTheSpreadBoxIsNotAChoice()
    {
        SnowflakeSettingsForm f = new(Now with { CapGB = 30, CapSpread = true }) { LimitMonth = false, SpreadMonth = false };   // greyed out, whatever is in it
        IReadOnlyDictionary<string, JsonElement> c = f.Changes()!;
        Assert.Equal(["capGB"], c.Keys);   // the limit is taken off; whether it was spread is left as it was
        Assert.Equal(0, c["capGB"].GetInt32());
        SnowflakeSettingsForm none = new(Now) { SpreadMonth = true };
        Assert.Null(none.Changes());
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(-5, "")]
    [InlineData(1, "about 33 MB a day")]
    [InlineData(29, "about 967 MB a day")]
    [InlineData(30, "about 1 GB a day")]
    [InlineData(100, "about 3.3 GB a day")]
    public void TheDailyShareIsSaidInPlainWords(int gb, string said)
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-AU");
            Assert.Equal(said, SnowflakeSettingsForm.DailyShareText(gb));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void OnlyALowerPeopleLimitWarns()
    {
        SnowflakeSettingsForm f = new(Now) { People = 5 };   // the saved limit (Now) is 10
        Assert.True(f.LowersPeopleLimit);
        Assert.Contains("Anyone you are helping moves to another volunteer.", f.Warning, StringComparison.Ordinal);
        f = new SnowflakeSettingsForm(Now) { PauseOnBattery = false };
        Assert.Null(f.Warning);   // battery and the monthly limit apply at once, with nobody dropped
    }

    [Theory]
    [InlineData(10, true, 5, true)]       // lower: the proxy restarts at once, so it warns
    [InlineData(10, true, 1, true)]
    [InlineData(10, true, 20, false)]     // higher: it waits for nobody to be connected, so nobody is dropped and nothing is asked
    [InlineData(10, false, 10, false)]    // no limit: higher still
    [InlineData(10, true, 10, false)]     // no change at all
    [InlineData(0, true, 10, true)]       // a limit where there was none: fewer can come, so it restarts at once and warns
    [InlineData(0, true, 200, true)]
    [InlineData(0, false, 10, false)]     // still no limit
    public void ALimitOnPeopleWarnsOnlyWhenItIsLowered(int saved, bool limit, int people, bool warns)
    {
        SnowflakeSettingsForm f = new(Now with { Capacity = saved }) { LimitPeople = limit, People = people };
        Assert.Equal(warns, f.LowersPeopleLimit);
        Assert.Equal(warns, f.Warning is not null);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(201, true)]
    [InlineData(1, false)]
    [InlineData(200, false)]
    public void PeopleAtOnceMustBeFromOneTo200WhenLimited(int people, bool problem)
    {
        SnowflakeSettingsForm f = new(Now) { People = people };
        Assert.Equal(problem, f.Problem is not null);
        Assert.Equal(problem, f.Changes() is null && people != 10);
    }

    [Fact]
    public void ABadChoiceSendsNothingAndOffBoxesAreIgnored()
    {
        SnowflakeSettingsForm f = new(Now) { LimitMonth = true, MonthGB = 0 };
        Assert.NotNull(f.Problem);
        Assert.Null(f.Changes());
        f.LimitMonth = false;   // off: the 0 behind it no longer matters
        Assert.Null(f.Problem);
        f.MonthStartsOnDay = 29;
        Assert.Null(f.Problem);   // nor does a day in its greyed-out box: the person cannot edit it, so it cannot block Save
        f.MonthStartsOnDay = 0;
        Assert.Null(f.Problem);
        f.LimitMonth = true;      // on: the box can be edited, so it is checked
        f.MonthGB = 5;
        Assert.Equal("Type a day from 1 to 28.", f.Problem);
        f.MonthStartsOnDay = 29;
        Assert.Equal("Type a day from 1 to 28.", f.Problem);
    }

    [Fact]
    public void ADayInAGreyedOutBoxIsNeverSent()
    {
        SnowflakeSettingsForm f = new(Now) { LimitMonth = false, MonthStartsOnDay = 17, PauseOnBattery = false };
        IReadOnlyDictionary<string, JsonElement> c = f.Changes()!;
        Assert.Equal(["pauseOnBattery"], c.Keys.Order(StringComparer.Ordinal));   // not capDay: with no monthly limit the day is not a choice
        f.MonthStartsOnDay = 0;                      // a number that is not one, in a box that cannot be edited
        Assert.NotNull(f.Changes());                 // Save still works
        Assert.DoesNotContain("capDay", f.Changes()!.Keys);
        f.LimitMonth = true;
        f.MonthGB = 20;
        f.MonthStartsOnDay = 17;
        Assert.Equal(17, f.Changes()!["capDay"].GetInt32());   // on: it is a choice again
    }

    [Fact]
    public void TheWarningSaysAtLeastThreeMinutes()
    {
        Assert.Equal("Anyone you are helping moves to another volunteer. Sharing can stop for at least 3 minutes.",
            new SnowflakeSettingsForm(Now) { People = 5 }.Warning);
        Assert.DoesNotContain("about 3 minutes", new SnowflakeSettingsForm(Now) { People = 5 }.Warning, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryChangeTheFormMakesIsOneTheHelperAccepts()
    {
        SnowflakeSettingsForm f = new(Now) { People = 200, LimitMonth = true, MonthGB = 999999, MonthStartsOnDay = 28, PauseOnBattery = false };
        FakePcPlan(f.Changes()!);
    }

    private static void FakePcPlan(IReadOnlyDictionary<string, JsonElement> changes)
    {
        FakePc pc = new();
        SnowflakeSettingsChange op = new(pc, pc, pc, pc, pc, @"C:\ProgramData\SGC Labs\Snowflake", pc, pc);
        Assert.NotEmpty(op.Plan(new Dictionary<string, JsonElement>(changes) { ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid) }));
    }

    // ---- pause on a metered connection

    [Fact]
    public void PauseOnMeteredStartsAsInUseAndOnlyAChangeIsSent()
    {
        Assert.False(new SnowflakeSettingsForm(Now).PauseOnMetered);
        SnowflakeSettingsForm on = new(Now with { PauseOnMetered = true });
        Assert.True(on.PauseOnMetered);
        Assert.Null(on.Changes());
        on.PauseOnMetered = false;
        IReadOnlyDictionary<string, JsonElement> c = on.Changes()!;
        Assert.Equal(["pauseOnMetered"], c.Keys);
        Assert.False(c["pauseOnMetered"].GetBoolean());
        Assert.Null(on.Warning);   // it applies at once and nobody is dropped by the change itself
        SnowflakeSettingsForm off = new(Now) { PauseOnMetered = true };
        Assert.True(off.Changes()!["pauseOnMetered"].GetBoolean());
    }

    // ---- the save after a settings reset, and a problem for each box

    [Fact]
    public void AfterAResetEverySettingIsSentAndLookingIsStillNoChange()
    {
        SnowflakeSettingsForm f = new(Now, 8) { AfterReset = true };
        Assert.Null(f.Edits());
        IReadOnlyDictionary<string, JsonElement> all = f.Changes()!;
        Assert.Equal(["afterReset", "capDay", "capGB", "capSpread", "capacity", "keepLogs", "pauseOnBattery", "pauseOnMetered", "rateMbit"], all.Keys.Order(StringComparer.Ordinal));
        Assert.True(all["afterReset"].GetBoolean());
        Assert.Equal((10, 8), (all["capacity"].GetInt32(), all["rateMbit"].GetInt32()));
        FakePcPlan(all);
        f.SendsMetered = f.SendsSpeed = false;
        Assert.Equal(["afterReset", "capDay", "capGB", "capSpread", "capacity", "keepLogs", "pauseOnBattery"], f.Changes()!.Keys.Order(StringComparer.Ordinal));
        f.People = 0;
        Assert.Null(f.Changes());   // a wrong number sends nothing, after a reset too
    }

    [Fact]
    public void AfterAResetASmallerPeopleLimitWarnsOfNothing()
    {
        SnowflakeSettingsForm f = new(Now) { People = 5 };
        Assert.True(f.LowersPeopleLimit);
        f.AfterReset = true;
        Assert.False(f.LowersPeopleLimit);
        Assert.Null(f.Warning);
        Assert.Equal(5, f.Changes()!["capacity"].GetInt32());
    }

    [Fact]
    public void DeletingLogsGoesWithTheSaveAfterAReset()
    {
        SnowflakeSettingsForm f = new(Now) { AfterReset = true, KeepLogs = false, DeleteKept = true };
        IReadOnlyDictionary<string, JsonElement> all = f.Changes()!;
        Assert.True(all["deleteLogs"].GetBoolean());
        Assert.False(all["keepLogs"].GetBoolean());
    }

    [Fact]
    public void EachBoxHasItsOwnProblemAndAGreyedBoxHasNone()
    {
        SnowflakeSettingsForm f = new(Now) { LimitPeople = true, People = 0, LimitMonth = true, MonthGB = 0, MonthStartsOnDay = 29, LimitSpeed = true, SpeedMbit = 0 };
        Assert.Equal(("Type a number from 1 to 200.", "Type a number from 1 to 999999.", "Type a day from 1 to 28.", "Type a number from 1 to 10000."), (f.PeopleProblem, f.MonthProblem, f.DayProblem, f.SpeedProblem));
        Assert.Equal(f.PeopleProblem, f.Problem);
        f.LimitPeople = f.LimitMonth = f.LimitSpeed = false;
        Assert.Equal((null, null, null, null), (f.PeopleProblem, f.MonthProblem, f.DayProblem, f.SpeedProblem));
    }

    [Fact]
    public void TheSpeedInUseCanComeLaterAndIsNoChange()
    {
        SnowflakeSettingsForm f = new(Now, 0);
        f.SpeedWas(8);
        Assert.Equal((true, 8), (f.LimitSpeed, f.SpeedMbit));
        Assert.Null(f.Edits());
        f.LimitSpeed = false;
        Assert.Equal(0, f.Changes()!["rateMbit"].GetInt32());
    }
}
