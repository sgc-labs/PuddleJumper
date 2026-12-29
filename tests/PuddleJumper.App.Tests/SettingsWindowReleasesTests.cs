// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// "Check for new versions" is in Settings' Privacy card, on unless the person turns it off. It is the person's own choice, kept in their part of the
// registry, so Save writes it without asking Windows' permission, as it does "Open Puddle Jumper when I sign in to Windows".
public sealed partial class SettingsWindowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheReleasesSwitchShowsTheChoiceKept(bool on) => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), checkReleases: on);
        Assert.Equal(on, w.ACheckReleases.IsChecked == true);
        Assert.Equal("Check for new versions", AutomationProperties.GetName(w.ACheckReleases));
        Assert.Equal(Visibility.Visible, w.ACheckReleases.Visibility);
        Assert.Equal(SettingsWindow.ReleasesNoteText, w.AReleasesNote.Text);
        Assert.Equal("About checking for new versions", AutomationProperties.GetName(w.AReleasesInfo));
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void ReleasesNoteGivesTimingGitHubAndAddress()
    {
        string note = SettingsWindow.ReleasesNoteText;
        Assert.Contains("after each start, then about once a day", note, StringComparison.Ordinal);
        Assert.Contains("GitHub", note, StringComparison.Ordinal);
        Assert.Contains("internet address", note, StringComparison.Ordinal);
        Assert.DoesNotContain("downloaded", note, StringComparison.OrdinalIgnoreCase);   // an update is, once it is asked for
    }

    [Fact]
    public void TheReleasesSwitchChangedIsAChangeAndBackAgainIsNot() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), checkReleases: true);
        w.ACheckReleases.IsChecked = false;
        Assert.True(w.HasUnsavedChanges);
        w.ACheckReleases.IsChecked = true;
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveWritesOnlyTheReleasesSwitchAndCloses(bool was) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, checkReleases: was);
        w.ACheckReleases.IsChecked = !was;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal([!was], p.ReleaseWrites);
        Assert.Empty(p.SignInWrites);
        Assert.Empty(p.Saved);   // nothing for the helper: no permission question
    });

    [Fact]
    public void SaveWithTheReleasesSwitchUnchangedNeverWritesIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, checkReleases: true);
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.ReleaseWrites);
    });

    [Fact]
    public void RefusedReleasesSaveSaysSoUndoesSignInStaysOpenUnsaved() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { ReleasesThrows = new UnauthorizedAccessException() };
        SettingsWindow w = Make(p, signIn: false, checkReleases: true);
        w.ASignIn.IsChecked = true;
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible));
        Assert.Equal("Windows would not save the new-version choice.", w.AProblem.Text);
        Assert.Equal([true, false], p.SignInWrites);   // written, then put back as it was
        Assert.False(p.Closed);
        Assert.Empty(p.Saved);
        Assert.True(w.HasUnsavedChanges);
        w.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASaveThatDoesNotGoThroughPutsTheReleasesChoiceBack(bool declined) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Declined = declined, SaveDone = false };
        SettingsWindow w = Make(p, checkReleases: true);
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal([false, true], p.ReleaseWrites);
        Assert.False(p.Closed);
        Assert.False(w.ACheckReleases.IsChecked);   // the person's choice stays on show, unsaved
        Assert.True(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void BothChoicesStuckSaysBothChanged() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Declined = true, SaveDone = false, SignInWritesBeforeRefusal = 1, ReleaseWritesBeforeRefusal = 1 };
        SettingsWindow w = Make(p, signIn: false, checkReleases: true);
        w.ASignIn.IsChecked = true;
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal("Only the sign-in and new-version choices were saved.", w.AProblem.Text);
        w.Close();
    });

    [Fact]
    public void AStuckReleasesChoiceIsNamedBriefly() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Declined = true, SaveDone = false, ReleaseWritesBeforeRefusal = 1 };
        SettingsWindow w = Make(p, checkReleases: true);
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal("Only the new-version choice was saved.", w.AProblem.Text);
        Assert.InRange(w.AProblem.Text.Split(' ').Length, 1, 8);
        w.Close();
    });

    [Fact]
    public void AnOddPutBackFailureNamesOnlyReleases() => Sta.Run(() =>
    {
        // the save throws, and putting the choice back throws something no one expected: only the choice that was written, and is still as saved, is named
        Sta.UseDispatcherContext();
        Probe p = new() { SaveThrows = new InvalidOperationException(), ReleaseWritesBeforeRefusal = 1, ReleaseRefusal = new NotSupportedException() };
        SettingsWindow w = Make(p, signIn: false, checkReleases: true);
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Empty(p.SignInWrites);
        Assert.Equal([false], p.ReleaseWrites);
        Assert.Equal("Only the new-version choice was saved.", w.AProblem.Text);
        w.Close();
    });

    [Fact]
    public void EachMixOfStuckChoicesHasItsMessage()
    {
        Assert.Null(OwnChoice.OnlySaved([]));
        Assert.Equal("Only the sign-in choice was saved.", OwnChoice.OnlySaved(["sign-in"]));
        Assert.Equal("Only the sign-in and new-version choices were saved.", OwnChoice.OnlySaved(["sign-in", "new-version"]));
        Assert.Equal("Only the sign-in, new-version, theme and on-top choices were saved.", OwnChoice.OnlySaved(["sign-in", "new-version", "theme", "on-top"]));
    }
}
