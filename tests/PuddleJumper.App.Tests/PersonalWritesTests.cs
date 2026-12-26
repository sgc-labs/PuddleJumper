// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;
using PuddleJumper.Core;

namespace PuddleJumper.App.Tests;

/// <summary>A copy left with administrator rights writes none of the person's own choices.</summary>
public sealed class PersonalWritesTests
{
    private static readonly bool[] EitherWay = [false, true];

    /// <summary>Such a copy, until it is disposed.</summary>
    internal sealed class HeldBack : IDisposable
    {
        internal HeldBack() => PersonalWrites.WhyNot = UnelevatedStart.RestartFailedNote;

        public void Dispose() => PersonalWrites.WhyNot = null;
    }

    [Theory]
    [InlineData(nameof(StartOutcome.CarryOn))]
    [InlineData(nameof(StartOutcome.SayRestartFailed))]
    [InlineData(nameof(StartOutcome.SayStillElevated))]
    public void ACopyThatMayNotSaveAlwaysSaysWhy(string named)
    {
        StartOutcome outcome = Enum.Parse<StartOutcome>(named);
        Assert.Equal(Program.MaySave(outcome), UnelevatedStart.NoteFor(outcome) is null);
    }

    [Fact]
    public void ThatSharingWasStartedIsWrittenOnlyWhereItMayBe()
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            using (new HeldBack()) { SharedBefore.Remember(user, 1); }
            Assert.Empty(user.GetSubKeyNames());
            SharedBefore.Remember(user, 1);
            Assert.Equal(1, SharedBefore.Read(user));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false); }
    }

    [Fact]
    public void OpeningAtSignInIsTurnedOnAndKeptOnlyWhereItMayBe()
    {
        List<string> wrote = [];
        bool TurnOn() => SignInStart.TurnOnAfterFirstStart(() => false, _ => wrote.Add("on"));
        void Refresh(bool owns) => SignInStart.Refresh(owns, () => wrote.Add("refresh"));
        using (new HeldBack())
        {
            Assert.False(TurnOn());
            Refresh(owns: true);
        }
        Refresh(owns: false);
        Assert.Empty(wrote);
        Assert.True(TurnOn());
        Refresh(owns: true);
        Assert.Equal(["on", "refresh"], wrote);
    }

    [Fact]
    public void WindowPlacesAreKeptOnlyWhereTheyMayBe()
    {
        List<string> kept = [];
        using (new HeldBack()) { App.KeepWindowPlaces(kept.Add); }
        Assert.Empty(kept);
        App.KeepWindowPlaces(kept.Add);
        Assert.Equal([SupportReportFile.AppName], kept);
    }

    /// <summary>The main window gives Settings the reason; what sharing does can still be changed and saved.</summary>
    [Fact]
    public void SettingsGreysTheFourOwnChoicesAndSaysWhy() => Sta.Run(() =>
    {
        foreach (bool held in EitherWay)
        {
            using IDisposable? back = held ? new HeldBack() : null;
            MainWindow main = new(new ProxyStatus())
            {
                NewSettingsWindow = now => new SettingsWindow(now, 0, signIn: true),
            };
            SettingsWindow w = main.MakeSettingsWindow(SnowflakeSettings.Default(9999), () => Task.FromResult<int?>(0));
            Looks.ShowOutOfSight(w);
            Assert.All([w.ATheme, w.AOnTop, w.ASignIn, w.ACheckReleases], (System.Windows.Controls.Control c) => Assert.Equal(!held, c.IsEnabled));
            Assert.Same(w.FindResource(held ? "Brand.TextDisabled" : "Brand.Text"), w.AThemeLabel.Foreground);
            Assert.Same(w.FindResource(held ? "Brand.TextDisabled" : "Brand.TextSecondary"), w.ASignInNote.Foreground);
            Assert.Equal(held, w.AStandardNote.IsVisible);
            Assert.Equal(held ? UnelevatedStart.RestartFailedNote : string.Empty, w.AStandardNote.Text);
            Assert.True(w.ALimitPeople.IsEnabled && w.ASave.IsEnabled);
            Assert.False(w.HasUnsavedChanges);
            w.Close();
            main.Close();
        }
    });
}
