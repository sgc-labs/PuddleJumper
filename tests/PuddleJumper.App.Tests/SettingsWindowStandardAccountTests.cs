// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>What a standard account gets: the choices about sharing to read, and nothing the helper would only refuse.</summary>
public sealed partial class SettingsWindowTests
{
    private static readonly string[] CloseAndSave = ["AClose", "ASave"];
    private static readonly bool[] OffThenOn = [false, true];

    private static SettingsWindow Standard(Probe p, int? speed = 0, bool home = false, bool? signIn = false)
    {
        SettingsWindow w = Make(p, speed: speed, home: home, signIn: signIn);
        w.ForStandardAccount();
        return w;
    }

    [Theory]
    [InlineData(SharingProgramState.UpdateReady, "An administrator has to update Snowflake (the program that does the sharing).")]
    [InlineData(SharingProgramState.NeedsRepair, "An administrator has to repair Snowflake (the program that does the sharing).")]
    [InlineData(SharingProgramState.Different, "An administrator has to replace Snowflake (the program that does the sharing).")]
    public void AStandardAccountSeesTheChoicesAboutSharingAndIsOfferedNothingThatOnlyAnAdministratorCanDo(SharingProgramState state, string line) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = state, Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Standard(p, speed: 10);
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.Package, null);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible && p.Looked.Count == 1));
        Settle(Looked(w));
        Assert.Equal(line, w.AUpdateText.Text);
        Assert.Equal(PuddleJumper.App.SettingsWindow.StandardText + Environment.NewLine + PuddleJumper.Core.SnowflakeSummary.AskAnAdministrator, w.AStandardNote.Text);
        Assert.True(w.AStandardNote.IsVisible);
        Assert.All(new Control[] { w.ALimitPeople, w.APeople, w.ALimitMonth, w.AGB, w.ADay, w.ASpread, w.ALimitSpeed, w.ASpeed, w.APause, w.AMetered, w.AKeepLogs }, c => Assert.False(c.IsEnabled, c.Name));
        Assert.All(new[] { w.ADayLabel, w.APeopleUnit, w.AGBUnit, w.ASpeedUnit }, t => Assert.Same(w.FindResource("Brand.TextDisabled"), t.Foreground));
        Assert.True(w.ASignIn.IsEnabled);
        Assert.True(w.ACheckReleases.IsEnabled);
        // the only buttons left are the two that close the window: none that the helper would refuse
        Assert.Equal(CloseAndSave, Looks.Walk(w).OfType<Button>().Where(b => b.IsVisible).Select(b => b.Name).Order(StringComparer.Ordinal));
        Assert.False(w.ARemoveTitle.IsVisible);
        Assert.False(w.ADeleteLogsNote.IsVisible);
        Assert.Equal(PuddleJumper.App.SettingsWindow.StandardLogsNoteText, w.ALogsNote.Text);
        Assert.False(w.ACountryHelp.IsVisible);
        Assert.Equal(PuddleJumper.App.SettingsWindow.StandardSaveHelp, HelpOf(w.ASave));
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void TheDayOfTheMonthIsGreyedOnlyWhileItsBoxIs() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        foreach (bool on in OffThenOn)
        {
            w.ALimitMonth.IsChecked = on;
            w.UpdateLayout();
            Assert.Equal(on, w.ADay.IsEnabled);
            Assert.Same(w.FindResource(on ? "Brand.Text" : "Brand.TextDisabled"), w.ADayLabel.Foreground);
        }
        w.ALimitMonth.IsChecked = false;
        w.Close();
    });

    [Fact]
    public void EachUnitIsGreyedOnlyWhileItsBoxIs() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        foreach (bool on in OffThenOn)
        {
            w.ALimitPeople.IsChecked = on;
            w.ALimitMonth.IsChecked = on;
            w.UpdateLayout();
            Assert.Same(w.FindResource(on ? "Brand.TextSecondary" : "Brand.TextDisabled"), w.APeopleUnit.Foreground);
            Assert.Same(w.FindResource(on ? "Brand.TextSecondary" : "Brand.TextDisabled"), w.AGBUnit.Foreground);
        }
        w.ALimitPeople.IsChecked = false;
        w.ALimitMonth.IsChecked = false;
        w.Close();
    });

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 10)]   // Windows Home shows a stored speed limit as off: that is not a change for an account that cannot make one
    public void AStandardAccountSavesWithoutTheHelper(bool home, int speed) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Standard(p, speed: speed, home: home);
        Looks.ShowOutOfSight(w);
        Assert.False(w.HasUnsavedChanges);
        w.ASignIn.IsChecked = true;
        w.ACheckReleases.IsChecked = false;
        Assert.True(w.HasUnsavedChanges);
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        Click(w.ASave);
        Assert.True(Sta.Until(() => closed));
        Assert.Equal([true], p.SignInWrites);
        Assert.Equal([false], p.ReleaseWrites);
        Assert.Empty(p.Saved);
        Assert.Empty(p.HelperRuns);
        Assert.Empty(p.Asked);
    });

    private static readonly string[] CloseRemoveAndSave = ["AClose", "ARemove", "ARemoveAll", "ASave"];

    [Fact]
    public void LeftBehindShowsOnlyRemoveAndPerUserChoices() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.NotSetUp, Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p, settings: SnowflakeSettings.Default(SnowflakePorts.Lowest), speed: 10);
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.Package, null);
        w.ForLeftBehind();
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.SharingReads == 1));
        Looks.Settle(w);
        Assert.Equal(PuddleJumper.App.SettingsWindow.LeftBehindText, w.AStandardNote.Text);
        Assert.True(w.AStandardNote.IsVisible);
        // the limits, the logs and the countries are not there to show, and none of the choices about sharing can be reached
        Assert.All(new FrameworkElement[] { w.ALimitsTitle, w.ALimitsCard, w.AKeepLogsRow, w.ADeleteLogsRow, w.ALogsDivider, w.ACountriesTitle, w.ACountriesCard }, e => Assert.False(e.IsVisible, e.Name));
        Assert.All(new Control[] { w.ALimitPeople, w.APeople, w.ALimitMonth, w.AGB, w.ADay, w.ASpread, w.ALimitSpeed, w.ASpeed, w.APause, w.AMetered, w.AKeepLogs }, c => Assert.False(c.IsEnabled, c.Name));
        Assert.Empty(p.Looked);   // no lists to look at
        Assert.True(w.ASignIn.IsEnabled);
        Assert.True(w.ACheckReleases.IsEnabled);
        Assert.True(w.ARemoveTitle.IsVisible);
        Assert.False(w.AUpdate.IsVisible);   // nothing to update: set up comes after the removal, from the main window
        Assert.Equal(CloseRemoveAndSave, Looks.Walk(w).OfType<Button>().Where(b => b.IsVisible).Select(b => b.Name).Order(StringComparer.Ordinal));
        Assert.False(w.HasUnsavedChanges);
        Click(w.ARemove);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(1, p.Removed);
        Assert.True(w.Removed);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeftBehindForAStandardAccountShowsNoLimitsAndNoRemove(bool standardFirst) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.NotSetUp, Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p, settings: SnowflakeSettings.Default(SnowflakePorts.Lowest), speed: 10);
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.Package, null);
        if (standardFirst) { w.ForStandardAccount(); w.ForLeftBehind(); }
        else { w.ForLeftBehind(); w.ForStandardAccount(); }
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.SharingReads == 1));
        Looks.Settle(w);
        Assert.Equal(PuddleJumper.App.SettingsWindow.LeftBehindStandardText + Environment.NewLine + PuddleJumper.Core.SnowflakeSummary.AskAnAdministrator, w.AStandardNote.Text);
        // the defaults it was made with are not this PC's limits: none of them is shown, and nothing only an administrator can do is offered
        Assert.All(new FrameworkElement[] { w.ALimitsTitle, w.ALimitsCard, w.AKeepLogsRow, w.ADeleteLogsRow, w.ACountriesTitle, w.ACountriesCard, w.ARemoveTitle, w.ARemove, w.ARemoveAll }, e => Assert.False(e.IsVisible, e.Name));
        Assert.Equal(CloseAndSave, Looks.Walk(w).OfType<Button>().Where(b => b.IsVisible).Select(b => b.Name).Order(StringComparer.Ordinal));
        Assert.True(w.ASignIn.IsEnabled);
        Assert.Empty(p.Looked);
        w.Close();
    });
}
