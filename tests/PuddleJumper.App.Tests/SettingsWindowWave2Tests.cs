// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// The second round of review of Settings (issues sgc-labs/Chappaai#252, sgc-labs/Chappaai#253): the facts a person needs reach a screen reader through the control the keyboard lands on, and "Pause on battery" is there only on a PC that has a
// battery, without ever touching what is saved. Same probe and same way of making the window as the rest of SettingsWindowTests.
public sealed partial class SettingsWindowTests
{
    // ---- facts a person needs are in the help text of what the keyboard reaches, and said when they appear

    [Fact]
    public void ThatTheSpeedLimitIsAGuideIsInTheHelpTextOfItsSwitchAndItsBoxAndIsSaidWhenItAppears() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), null, speed: 0);
        foreach (UIElement control in new UIElement[] { w.ALimitSpeed, w.ASpeed })
        {
            Assert.Contains(SettingsWindow.SpeedGuideText, HelpOf(control), StringComparison.Ordinal);
        }
        Assert.Contains("1 to", HelpOf(w.ASpeed), StringComparison.Ordinal);                  // the range is still there
        Assert.Contains("the fastest it may send", HelpOf(w.ALimitSpeed), StringComparison.Ordinal);
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.ASpeedGuide));
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            w.ALimitSpeed.IsChecked = true;
            Assert.Contains(w.ASpeedGuide, said);   // switching the limit on says it is a guide, to a reader that is not looking at the line
            said.Clear();
            w.ALimitSpeed.IsChecked = false;
            Assert.DoesNotContain(w.ASpeedGuide, said);   // and nothing is said when it goes
        }
        w.Close();
    });

    [Fact]
    public void ThatTheSpeedCouldNotBeReadIsInTheHelpTextOfTheSwitchThatIsGreyedOutBecauseOfIt() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), null, speed: null);
        Assert.Contains(SettingsWindow.SpeedUnknownText, HelpOf(w.ALimitSpeed), StringComparison.Ordinal);
        Assert.Equal(SettingsWindow.SpeedUnknownText, w.ASpeedUnknown.Text);
        Assert.False(w.ALimitSpeed.IsEnabled);
        Assert.EndsWith(SettingsWindow.SpeedUnknownText, HelpOf(w.ASpeedInfo), StringComparison.Ordinal);   // Tab skips the greyed switch and lands on its "i"
        SettingsWindow known = Make(new Probe(), null, speed: 0);
        Assert.DoesNotContain(SettingsWindow.SpeedUnknownText, HelpOf(known.ALimitSpeed), StringComparison.Ordinal);
        w.Close();
        known.Close();
    });

    [Theory]
    [InlineData(GeoIpState.NotThere, false)]
    [InlineData(GeoIpState.Unreadable, true)]
    [InlineData(GeoIpState.Old, false)]
    public void WhyCountsAreOffOrOldIsInTheHelpTextOfTheGlyphInTheRowAndIsSaidWhenItAppears(GeoIpState state, bool fixable) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        // the first look, as the window opens, is read with the window and not announced (issue sgc-labs/Chappaai#245, held in SettingsWindowTests); a reason that appears after a later look is said as it appears
        Probe p = new() { Report = new GeoIpReport(GeoIpState.Current, Made, Fixable: false) };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        p.Report = new GeoIpReport(state, state is GeoIpState.NotThere or GeoIpState.Unreadable ? null : Made, fixable);
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            Settle(Looked(w));
        }
        string reason = SettingsWindow.CountryReason(p.Report);
        Assert.NotEmpty(reason);
        Assert.Equal(reason, w.ACountryReason.Text);
        Assert.Contains(reason, HelpOf(w.ACountryInfo), StringComparison.Ordinal);   // tabbing to the glyph is enough to hear why
        Assert.StartsWith(SettingsWindow.CountryInfoHelp, HelpOf(w.ACountryInfo), StringComparison.Ordinal);
        Assert.Contains(w.ACountryReason, said);
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.ACountryReason));
        // and when counts are on and current there is nothing to explain, so the glyph says only what it does
        p.Report = new GeoIpReport(GeoIpState.Current, Made, Fixable: false);
        Settle(Looked(w));
        Assert.Equal(SettingsWindow.CountryInfoHelp, HelpOf(w.ACountryInfo));
        w.Close();
    });

    private static readonly string[] SpreadFacts = ["stops for the rest of the day", "a thirtieth of the monthly amount", "starts again at midnight"];

    [Fact]
    public void WhatSpreadDoesAtItsLimitIsInTheHelpTextOfItsSwitch() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), Now with { CapGB = 60 });
        foreach (string part in SpreadFacts)
        {
            Assert.Contains(part, HelpOf(w.ASpread), StringComparison.Ordinal);
        }
        w.Close();
    });

    // ---- issue 253: Pause on battery only where there is a battery

    [Theory]
    [InlineData(true, 128, false)]    // Windows says there is no system battery: a desktop PC
    [InlineData(true, 0, true)]       // a battery, in use or full
    [InlineData(true, 1, true)]       // high
    [InlineData(true, 2, true)]       // low
    [InlineData(true, 4 | 8, true)]   // critical and charging
    [InlineData(true, 255, true)]     // unknown: shown, since pausing on battery may matter
    [InlineData(false, 128, true)]    // the call failed: not sure is not "no battery"
    [InlineData(false, 0, true)]
    [InlineData(false, 255, true)]
    public void TheChoiceIsHiddenOnlyWhenWindowsClearlySaysThereIsNoBattery(bool callWorked, int flag, bool shown) =>
        Assert.Equal(shown, BatteryPresence.IsShown(callWorked, (byte)flag));

    /// <summary>What Windows' answer comes to, through the reading itself (not only the rule): no battery hides the choice, everything else and every failure shows it.</summary>
    [Theory]
    [InlineData(true, 128, false)]
    [InlineData(true, 128 | 8, false)]   // "no battery" with a bit that says nothing about one
    [InlineData(true, 0, true)]
    [InlineData(true, 255, true)]
    [InlineData(false, 128, true)]       // the call failed: what it left in the flag is not believed
    public void TheReadingGoesByWhatWindowsAnswers(bool worked, int flag, bool shown) =>
        Assert.Equal(shown, BatteryPresence.Read(() => (worked, (byte)flag)));

    [Fact]
    public void ACallThatThrowsCountsAsCouldNotSaySoTheChoiceIsShown()
    {
        foreach (Exception e in new Exception[] { new System.ComponentModel.Win32Exception(5), new DllNotFoundException(), new EntryPointNotFoundException(), new System.Runtime.InteropServices.MarshalDirectiveException() })
        {
            Assert.True(BatteryPresence.Read(() => throw e));
        }
    }

    /// <summary>Windows' answer read a second way, independently of the app's structure: the twelve bytes of SYSTEM_POWER_STATUS, of which <c>BatteryFlag</c> is the second.</summary>
    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "GetSystemPowerStatus", ExactSpelling = true)]
    [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool PowerStatusBytes([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPArray, SizeConst = 12)] byte[] status);

    [Fact]
    public void TheRealReadingAgreesWithWindowsReadAnotherWay() => Sta.Run(() =>
    {
        byte[] raw = new byte[12];
        bool worked = PowerStatusBytes(raw);
        bool expected = BatteryPresence.IsShown(worked, raw[1]);
        // the call, and the byte read from what it filled in: only the parts that say whether there is a battery, since on a laptop the charge bits (high, low, critical, charging) can change
        // between the two calls
        static (bool Worked, bool NoBattery, bool Unknown) Settled((bool Worked, byte BatteryFlag) answer) =>
            (answer.Worked, (answer.BatteryFlag & BatteryPresence.NoSystemBattery) != 0, answer.BatteryFlag == BatteryPresence.StatusUnknown);
        Assert.Equal(Settled((worked, raw[1])), Settled(BatteryPresence.AskWindows()));
        Func<bool>? before = BatteryPresence.Reader;
        BatteryPresence.Reader = null;   // Windows itself, whichever PC this is
        try { Assert.Equal(expected, BatteryPresence.Reported()); }
        finally { BatteryPresence.Reader = before; }
    });

    [Fact]
    public void WithABatteryTheSwitchIsThereAndOnAPcWithNoneItAndItsDividerAreGoneAndNothingIsWordedForIt() => Sta.Run(() =>
    {
        using (BatteryPresence.Force(true))
        {
            SettingsWindow with = Make(new Probe());
            Looks.ShowOutOfSight(with);
            Assert.True(with.BatteryShown);
            Assert.True(with.APause.IsVisible);
            Assert.True(with.APauseDivider.IsVisible);
            with.Close();
        }
        using (BatteryPresence.Force(false))
        {
            SettingsWindow without = Make(new Probe());
            Looks.ShowOutOfSight(without);
            Assert.False(without.BatteryShown);
            Assert.False(without.APause.IsVisible);
            Assert.False(without.APauseDivider.IsVisible);   // no empty row, and no line above nothing
            Assert.False(without.APause.IsTabStop && without.APause.IsVisible);
            Assert.Equal(true, without.APause.IsChecked);     // it still holds what is saved
            without.Close();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SavingOtherSettingsWithTheSwitchHiddenNeverChangesWhetherItPausesOnBattery(bool saved) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable none = BatteryPresence.Force(false);
        Probe p = new();
        SettingsWindow w = Make(p, Now with { PauseOnBattery = saved });
        Looks.ShowOutOfSight(w);
        Assert.False(w.APause.IsVisible);
        w.ALimitMonth.IsChecked = true;   // another change, which a person can make
        w.AGB.Text = "50";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        System.Collections.Generic.IReadOnlyDictionary<string, System.Text.Json.JsonElement> sent = p.Saved.Single();
        Assert.Contains("capGB", sent.Keys);
        Assert.DoesNotContain("pauseOnBattery", sent.Keys);   // not sent: the helper keeps what it has, whatever it is
    });

    [Fact]
    public void WithTheSwitchHiddenAndNothingElseChangedSaveHasNothingToSend() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable none = BatteryPresence.Force(false);
        Probe p = new();
        SettingsWindow w = Make(p, Now with { PauseOnBattery = false });
        Looks.ShowOutOfSight(w);
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.Saved);
    });
}
