// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class WindowAccessTests
{
    private static PjSettings Settings(bool saveDone = true) => new(Now, 0)
    {
        RunSave = _ => Task.FromResult(new ElevatedOutcome(new ElevatedResult(saveDone, saveDone ? null : "no", Undone: !saveDone), Declined: false)),
        Confirm = _ => true,
    };

    [Fact]
    public void TheTextBoxesInSettingsSayWhatNumberIsWanted() => Sta.Run(() =>
    {
        PjSettings w = Settings();
        foreach (TextBox box in new[] { w.APeople, w.AGB, w.ADay, w.ASpeed })
        {
            Assert.Contains("from 1", AutomationProperties.GetHelpText(box), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(AutomationControlType.Edit, Peer(box).GetAutomationControlType());
        }
        Assert.Contains("200", AutomationProperties.GetHelpText(w.APeople), StringComparison.Ordinal);   // the limits the form enforces
        Assert.Contains("28", AutomationProperties.GetHelpText(w.ADay), StringComparison.Ordinal);
        Assert.Contains(SnowflakeProxy.MaxMbit.ToString(System.Globalization.CultureInfo.CurrentCulture), AutomationProperties.GetHelpText(w.ASpeed), StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TabReachesRemoveAppOnlyIfThere() => Sta.Run(() =>
    {
        PjSettings w = Settings();
        Looks.ShowOutOfSight(w);
        Assert.DoesNotContain("Remove Puddle Jumper", TabOrder(w));   // a copy that is not installed has no app to remove
        w.UninstallPlan = new PuddleJumper.App.AppUninstallPlan(PuddleJumper.App.UninstallKind.InstalledAppsPage, null);
        w.UpdateLayout();
        Assert.Equal(["Remove Puddle Jumper", "Close settings", "Save", "Move window"], TabOrder(w).Where(NotTheScrollArea).TakeLast(4));
        w.Close();
    });

    [Fact]
    public void TabFollowsSettingsAndSkipsSwitchedOffBoxes() => Sta.Run(() =>
    {
        PjSettings w = Settings();
        Looks.ShowOutOfSight(w);
        Assert.Same(w.ALimitPeople, Looks.Focused(w));   // the first choice
        Assert.Equal(
            ["Limit people at once, how many", "About limiting people at once", "Limit data each month", "About the monthly limit", "About spreading it across the month", "Limit speed", "About the speed limit",
             "Pause on battery", "Pause on a limited-data connection", "About pausing on a limited-data connection", "Theme, Same as Windows", "Keep on top of other windows", "Keep logs", "About logs", "Check for new versions", "About checking for new versions", "About country counts", "Check again", "Close settings", "Save", "Move window"],
            TabOrder(w).Where(NotTheScrollArea));   // the month, day and speed boxes are off, so Tab goes past them, and so is the button that deletes logs while they are kept
        w.AKeepLogs.IsChecked = false;
        w.ALimitPeople.Focus();
        Assert.Equal(["Keep logs", "About logs", "Delete logs", "Check for new versions"], TabOrder(w).Where(NotTheScrollArea).Skip(12).Take(4));   // off: the button that deletes them comes after the note about them
        w.AKeepLogs.IsChecked = true;
        w.ALimitMonth.IsChecked = true;
        _ = Looks.Focused(w);
        w.ALimitPeople.Focus();
        Assert.Equal(
            ["Limit people at once, how many", "About limiting people at once", "Limit data each month", "Limit data each month, in gigabytes", "About the monthly limit",
             "Count months from day", "Spread it across the month"],
            TabOrder(w).Where(NotTheScrollArea).Take(7));
        w.Close();
    });

    [Fact]
    public void AnotherKeyDoesNotCloseAWindow() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();   // the save looks at the running program first, so it finishes on the window's own thread
        Assert.False(Looks.DialogEndedByKey(About(), 'x'));              // the helper says false when the key did nothing: a key test is never vacuous
        PjSettings w = Settings();
        w.RunSave = _ => Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false));   // never the real helper
        w.APeople.Text = "25";
        _ = w.APeople.Focus();
        Looks.ShowOutOfSight(w);
        Looks.Type(w, Looks.Enter);                                       // Enter is control text: the number box leaves it, so it types nothing into the box
        Assert.Equal("25", w.APeople.Text);
        w.Close();
    });

    [Fact]
    public void EscClosesTheSettingsAndEnterSaves() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjSettings cancelled = Settings();
        List<IReadOnlyDictionary<string, JsonElement>> saved = [];
        cancelled.RunSave = c => { saved.Add(c); return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false)); };
        cancelled.APeople.Text = "25";
        Assert.True(Looks.DialogEndedByKey(cancelled, Looks.Esc));
        Assert.Empty(saved);                                           // Esc is Close: nothing was sent
        PjSettings w = Settings();
        Assert.True(w.ASave.IsDefault);
        Assert.True(w.AClose.IsCancel);
        Assert.False(w.ARemoveAll.IsDefault || w.ARemoveAll.IsCancel);   // the one that removes things is never what Enter or Esc does
        w.RunSave = c => { saved.Add(c); return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false)); };
        w.APeople.Text = "25";
        _ = w.APeople.Focus();                                         // typing in a number box, Enter saves
        Assert.True(Looks.DialogEndedByKey(w, Looks.Enter));
        Assert.Equal(25, Assert.Single(saved)["capacity"].GetInt32());   // Enter pressed Save
    });

    [Fact]
    public void ASettingsErrorIsSaidAndFocusesTheBadBox() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjSettings w = Settings();
        Looks.ShowOutOfSight(w);
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        w.APeople.Text = "many";
        // the sentence is said under its own box as soon as it is typed, and Save is off until it is mended
        Assert.Equal(Visibility.Visible, w.APeopleError.Visibility);
        Assert.Same(w.APeopleErrorText, Assert.Single(said));
        Assert.False(w.ASave.IsEnabled);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);
        // asking to save says it again, and the keyboard goes to the box
        Click(w.ASave);
        Assert.Equal(2, said.Count);
        Assert.Same(w.APeople, Looks.Focused(w));
        Assert.Equal("many", w.APeople.SelectedText);        // selected, to be typed over
        Assert.Equal(w.APeopleErrorText.Text, Peer(w.APeopleErrorText).GetName());   // what a screen reader reads out is the sentence
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(w.APeopleErrorText));
        // a different box takes the keyboard
        w.APeople.Text = "5";
        Assert.True(w.ASave.IsEnabled);
        Assert.Equal(Visibility.Collapsed, w.APeopleError.Visibility);
        w.ALimitMonth.IsChecked = true;
        w.AGB.Text = "0";
        Click(w.ASave);
        Assert.Same(w.AGB, Looks.Focused(w));
        Assert.Contains("from 1 to 999999", w.AGBErrorText.Text, StringComparison.Ordinal);
        w.AGB.Text = "50";
        w.ADay.Text = "40";
        Click(w.ASave);
        Assert.Same(w.ADay, Looks.Focused(w));
        w.Close();
    });

    [Fact]
    public void ASpeedThatIsWrongTakesTheKeyboardToTheSpeedBox() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjSettings w = Settings();
        Looks.ShowOutOfSight(w);
        w.ALimitSpeed.IsChecked = true;
        w.ASpeed.Text = "fast";
        Click(w.ASave);
        Assert.Same(w.ASpeed, Looks.Focused(w));
        w.Close();
    });

    [Fact]
    public void ABadDayBehindAnOffSwitchIsNotAnError() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<IReadOnlyDictionary<string, JsonElement>> saved = [];
        PjSettings w = Settings();
        w.RunSave = c => { saved.Add(c); return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false)); };
        w.ALimitMonth.IsChecked = true;
        w.ADay.Text = "oops";
        w.ALimitMonth.IsChecked = false;   // the month limit was never wanted after all: its boxes are greyed out
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);   // no sentence about a box that cannot be reached
        Assert.True(Sta.Until(() => saved.Count == 1));
        Assert.Equal(["pauseOnBattery"], saved.Single().Keys);       // and the day was not changed
        w.Close();
    });

    [Fact]
    public void TheKeyboardIsGivenBackAfterASaveThatFailed() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjSettings w = Settings(saveDone: false);
        Looks.ShowOutOfSight(w);
        w.APeople.Text = "25";
        _ = w.ASave.Focus();
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.ASave.IsEnabled));
        Assert.Same(w.ASave, Looks.Focused(w));   // a disabled button loses the keyboard: it was handed back
        w.Close();
    });
}
