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
    private static readonly string[] CloseSaveAndTheme = ["AClose", "ASave", "ATheme"];
    private static readonly bool[] OffThenOn = [false, true];

    private static SettingsWindow Standard(Probe p, int? speed = 0, bool? signIn = false)
    {
        SettingsWindow w = Make(p, speed: speed, signIn: signIn);
        w.ForStandardAccount();
        return w;
    }

    [Fact]
    public void AStandardAccountSeesTheChoicesAboutSharingAndIsOfferedNothingThatOnlyAnAdministratorCanDo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Standard(p, speed: 10);
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.Package, null);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.Looked.Count == 1));
        Settle(Looked(w));
        Assert.Equal(PuddleJumper.App.SettingsWindow.StandardText + Environment.NewLine + PuddleJumper.Core.SnowflakeSummary.AskAnAdministrator, w.AStandardNote.Text);
        Assert.True(w.AStandardNote.IsVisible);
        Assert.All(new Control[] { w.ALimitPeople, w.APeople, w.ALimitMonth, w.AGB, w.ADay, w.ASpread, w.ALimitSpeed, w.ASpeed, w.APause, w.AMetered, w.AKeepLogs }, c => Assert.False(c.IsEnabled, c.Name));
        Assert.All(new[] { w.ADayLabel, w.APeopleUnit, w.AGBUnit, w.ASpeedUnit }, t => Assert.Same(w.FindResource("Brand.TextDisabled"), t.Foreground));
        Assert.True(w.ASignIn.IsEnabled);
        Assert.True(w.ACheckReleases.IsEnabled);
        Assert.True(w.ATheme.IsEnabled && w.AOnTop.IsEnabled);
        Assert.Same(w.ATheme, Looks.Focused(w));   // the first thing it can change
        // the only buttons left are the title bar's, the theme's and the two that close the window: none that the helper would refuse
        Assert.Equal(CloseSaveAndTheme, Looks.Walk((DependencyObject)w.Content).OfType<Button>().Where(b => b.IsVisible).Select(b => b.Name).Order(StringComparer.Ordinal));
        Assert.False(w.ARemoveTitle.IsVisible);
        Assert.False(w.ADeleteLogsNote.IsVisible);
        Assert.Equal(PuddleJumper.App.SettingsWindow.LogsNoteText, w.ALogsNote.Text);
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
    [InlineData(0)]
    [InlineData(10)]
    public void AStandardAccountSavesWithoutTheHelper(int speed) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Standard(p, speed: speed);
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
        Assert.Empty(p.Asked);
    });
}
