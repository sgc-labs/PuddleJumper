// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.TestSupport;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Telling people when a newer Puddle Jumper is out, and updating to it: the person's choice, kept in their part of the registry; the news shared by the timed
/// check, About's button, the main window's line and the tray; the timed check's timing and its switch; About's button and what it says; what an update left.
/// No test reaches the internet or starts a setup: the update is always a stand-in. The update's own steps are tested in sgc-shared.
/// </summary>
public sealed class ReleaseCheckTests
{
    /// <summary>The switch's answer is saved only by a copy without an administrator's elevated half.</summary>
    [Theory]
    [InlineData(nameof(StartOutcome.CarryOn), true)]
    [InlineData(nameof(StartOutcome.SayRestartFailed), false)]
    [InlineData(nameof(StartOutcome.SayStillElevated), false)]
    [InlineData(nameof(StartOutcome.Ended), false)]
    public void AnElevatedCopyThatCouldNotStartAgainSavesNothing(string outcome, bool saves) =>
        Assert.Equal(saves, Program.MaySave(Enum.Parse<StartOutcome>(outcome)));

    private static ReleaseVersion V(string text) => ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    // --- the person's choice ---

    [Fact]
    public void ChoiceDefaultsOnAndTurningOnCleansUp()
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            Assert.True(ReleaseChoice.Read(user));   // nothing kept: on

            ReleaseChoice.Write(user, on: false);
            Assert.False(ReleaseChoice.Read(user));
            using (RegistryKey? key = user.OpenSubKey(ReleaseChoice.KeyPath))
            {
                Assert.NotNull(key);
                Assert.Equal(RegistryValueKind.DWord, key.GetValueKind(ReleaseChoice.ValueName));
                Assert.Equal(0, key.GetValue(ReleaseChoice.ValueName));
            }

            ReleaseChoice.Write(user, on: true);
            Assert.True(ReleaseChoice.Read(user));
            using RegistryKey? software = user.OpenSubKey("Software");
            Assert.NotNull(software);   // Software itself is Windows' own, never taken away
            Assert.Empty(software.GetSubKeyNames());   // the value and both empty keys went: on is how a PC that never ran Puddle Jumper is
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void TurningOnIsSavedEvenWhenTheEmptyKeyCannotBeTakenAway()
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            ReleaseChoice.Write(user, on: false);
            System.Security.AccessControl.RegistryAccessRule noDelete = new(System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                System.Security.AccessControl.RegistryRights.Delete, System.Security.AccessControl.AccessControlType.Deny);
            using RegistryKey key = user.OpenSubKey(ReleaseChoice.KeyPath, writable: true)!;
            System.Security.AccessControl.RegistrySecurity rules = key.GetAccessControl();
            rules.AddAccessRule(noDelete);
            key.SetAccessControl(rules);
            try
            {
                Assert.Throws<UnauthorizedAccessException>(() => user.DeleteSubKey(ReleaseChoice.KeyPath));   // Windows does refuse it
                ReleaseChoice.Write(user, on: true);
                Assert.True(ReleaseChoice.Read(user));
                Assert.Null(key.GetValue(ReleaseChoice.ValueName));
            }
            finally
            {
                rules.RemoveAccessRule(noDelete);
                key.SetAccessControl(rules);
            }
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void TurningOnKeepsAnotherAppsSGCLabsKey()
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            using (RegistryKey other = user.CreateSubKey(@"Software\SGC Labs\Another App")) { other.SetValue("Kept", 1); }
            ReleaseChoice.Write(user, on: false);
            ReleaseChoice.Write(user, on: true);
            using RegistryKey? family = user.OpenSubKey(@"Software\SGC Labs");
            Assert.NotNull(family);
            Assert.Equal(["Another App"], family.GetSubKeyNames());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void OnlyADwordOfZeroTurnsItOff(int value, bool on)
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            using (RegistryKey key = user.CreateSubKey(ReleaseChoice.KeyPath)) { key.SetValue(ReleaseChoice.ValueName, value, RegistryValueKind.DWord); }
            Assert.Equal(on, ReleaseChoice.Read(user));
            using (RegistryKey key = user.CreateSubKey(ReleaseChoice.KeyPath)) { key.SetValue(ReleaseChoice.ValueName, "0", RegistryValueKind.String); }
            Assert.True(ReleaseChoice.Read(user));   // anything but the DWORD 0 the app writes is not taken as off
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "--anything" }, null)]
    [InlineData(new[] { "--check-for-new-versions" }, null)]
    [InlineData(new[] { ReleaseChoice.OnArgument }, true)]
    [InlineData(new[] { ReleaseChoice.OffArgument }, false)]
    [InlineData(new[] { ReleaseChoice.OnArgument, ReleaseChoice.OffArgument }, false)]   // asked both ways: off, which sends nothing
    public void ArgumentsAskForTheChoiceTheyName(string[] args, bool? asked) => Assert.Equal(asked, ReleaseChoice.Asked(args));

    // --- the news ---

    [Fact]
    public void EachNewerVersionIsToldOnce() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn("0.9.1", "0.9.1");
        using ReleaseNews news = new(update.Update);
        List<string?> told = [];
        news.Found += (_, _) => told.Add(news.Update.Version?.Text);
        foreach (string? newest in new[] { null, "0.9.0", "0.9.1", "0.9.1-beta" })
        {
            update.Newest = newest;
            Assert.NotEqual(UpdateAnswer.Newer, update.Check());
        }
        Assert.Empty(told);
        update.Newest = "0.9.2";
        Assert.Equal(UpdateAnswer.Newer, update.Check());
        _ = update.Check();
        update.Update.Later();
        _ = update.Check();
        Assert.Equal(["0.9.2"], told);
        update.Newest = "1.0.0";
        _ = update.Check();
        Assert.Equal(["0.9.2", "1.0.0"], told);
    });

    [Fact]
    public void TheTrayIsNotToldAgainOfAnUpdateThatWentWrong() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        using ReleaseNews news = new(update.Update);
        int told = 0;
        news.Found += (_, _) => told++;
        update.GoTo(UpdateStep.Downloading);
        update.Update.Cancel();
        Assert.True(Sta.Until(() => update.Update.Step == UpdateStep.Found));   // back to the button that offers it
        Assert.Equal(1, told);
    });

    [Fact]
    public void TheTrayIsToldWhenADownloadedUpdateWaits() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        using ReleaseNews news = new(update.Update);
        List<UpdateStep> told = [];
        news.Found += (_, _) => told.Add(news.Update.Step);
        update.GoTo(UpdateStep.Ready);
        _ = update.Check();   // the timed look meanwhile says nothing more
        Assert.Equal([UpdateStep.Found, UpdateStep.Ready], told);
    });

    [Fact]
    public void AVersionWhoseHashesCannotBeHadIsToldOfButOffersOnlyThePage() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.Vouched = false;
        using ReleaseNews news = new(update.Update);
        int told = 0;
        news.Found += (_, _) => told++;
        Assert.Equal(UpdateAnswer.Newer, update.Check());
        Assert.Equal((1, UpdateStep.PageOnly, 0), (told, news.Update.Step, update.Downloads));
    });

    [Fact]
    public void TheRunningVersionIsTheOneAboutShows()
    {
        Assert.NotNull(ReleaseCheck.Running);
        Assert.Equal(PjAbout.VersionOf(typeof(PjAbout).Assembly), ReleaseCheck.Running.Text);
    }

    // --- the timed check ---

    private sealed class Clock
    {
        public List<TimeSpan> Waits { get; } = [];

        public int Asked { get; set; }

        public TaskCompletionSource Gate { get; set; } = new();

        /// <summary>Lets <paramref name="rounds"/> waits pass at once, then holds the next until cancelled.</summary>
        public int Rounds { get; set; }

        public Task Wait(TimeSpan wait, CancellationToken stop)
        {
            Waits.Add(wait);
            if (Waits.Count <= Rounds) { return Task.CompletedTask; }
            return Task.Delay(Timeout.Infinite, stop);
        }
    }

    [Fact]
    public async Task FirstCheckIn5MinTo6HoursThenEvery20To28()
    {
        Clock clock = new() { Rounds = 3 };
        using ReleaseWatch watch = new(() => true, _ => { clock.Asked++; return Task.CompletedTask; }, clock.Wait, new Random(7));
        Task running = watch.RunAsync();
        Assert.Equal(4, clock.Waits.Count);   // three checks, and the wait for the fourth
        Assert.Equal(3, clock.Asked);
        Assert.InRange(clock.Waits[0], ReleaseWatch.FirstFrom, ReleaseWatch.FirstTo);
        foreach (TimeSpan wait in clock.Waits.Skip(1)) { Assert.InRange(wait, ReleaseWatch.EveryFrom, ReleaseWatch.EveryTo); }
        Assert.Equal(TimeSpan.FromMinutes(5), ReleaseWatch.FirstFrom);
        Assert.Equal(TimeSpan.FromHours(6), ReleaseWatch.FirstTo);
        Assert.Equal(TimeSpan.FromHours(20), ReleaseWatch.EveryFrom);
        Assert.Equal(TimeSpan.FromHours(28), ReleaseWatch.EveryTo);
        watch.Dispose();
        await running.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(running.IsCompletedSuccessfully);   // stopping ends it quietly
    }

    [Fact]
    public void SwitchIsReadAgainAndOffMeansNoCheck()
    {
        Clock clock = new() { Rounds = 3 };
        bool[] allowed = [false, true, false];
        int read = 0;
        using ReleaseWatch watch = new(() => allowed[read++], _ => { clock.Asked++; return Task.CompletedTask; }, clock.Wait, new Random(1));
        _ = watch.RunAsync();
        Assert.Equal(3, read);
        Assert.Equal(1, clock.Asked);   // only the round where it was on
    }

    [Fact]
    public void AFailedCheckIsQuietlyTriedAgain()
    {
        Clock clock = new() { Rounds = 3 };
        int round = 0;
        using ReleaseWatch watch = new(() => true, _ => ++round switch
        {
            1 => throw new InvalidOperationException("odd"),
            2 => Task.FromException(new OperationCanceledException()),   // a time limit, not the app stopping
            _ => Task.CompletedTask,
        }, clock.Wait, new Random(2));
        Task running = watch.RunAsync();
        Assert.Equal(3, round);
        Assert.False(running.IsCompleted);   // still waiting for the next
    }

    [Fact]
    public void TheRandomTimeIsSpreadAcrossTheWholeWindow()
    {
        using ReleaseWatch watch = new(() => false, _ => Task.CompletedTask, (_, _) => Task.CompletedTask, new Random(3));
        TimeSpan[] times = [.. Enumerable.Range(0, 2000).Select(_ => watch.Between(ReleaseWatch.EveryFrom, ReleaseWatch.EveryTo))];
        Assert.All(times, t => Assert.InRange(t, ReleaseWatch.EveryFrom, ReleaseWatch.EveryTo));
        Assert.True(times.Min() < TimeSpan.FromHours(20.5));
        Assert.True(times.Max() > TimeSpan.FromHours(27.5));
    }

    // --- About's button ---

    private static PjAbout About(UpdateStandIn update, Action? open = null) =>
        new(page =>
        {
            Assert.Equal(RefusalFixes.DownloadPage, page.FileName);
            open?.Invoke();
            return null;
        }, Path.GetTempPath(), () => true, new ReleaseNews(update.Update));

    private static void PressCheck(PjAbout w)
    {
        Click(w.ACheckNew);
        Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled && w.ANewState.Text != PjAbout.CheckingText || w.AGetNew.Visibility == Visibility.Visible));
    }

    [Fact]
    public void AboutHasTheButtonAndNothingIsSaidUntilItIsPressed() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        PjAbout w = About(update);
        Assert.Equal("Check for a newer version", w.ACheckNew.Content);
        Assert.Equal("Asks GitHub, which sees your internet address.", AutomationProperties.GetHelpText(w.ACheckNew));
        foreach (UIElement hidden in new UIElement[] { w.ANewState, w.AGetNew, w.AOpenPage, w.AOpenNew }) { Assert.Equal(Visibility.Collapsed, hidden.Visibility); }
        w.Close();
    });

    [Fact]
    public void AboutSwapsTheCheckForTheUpdateButton() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn(newest: "0.9.2");
        PjAbout w = About(update, () => Assert.Fail("the page was opened"));
        PressCheck(w);
        Assert.Equal("Update to 0.9.2", w.AGetNew.Content);
        Assert.Equal("Downloads it, then opens setup.", AutomationProperties.GetHelpText(w.AGetNew));
        Assert.Equal(Visibility.Collapsed, w.ACheckNew.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ANewState.Visibility);   // the button says it
        Assert.Equal(0, update.Downloads);   // finding it downloads nothing
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        Click(w.AGetNew);
        Assert.True(Sta.Until(() => update.Downloads == 1));
        Assert.Equal(UpdateStep.Downloading, update.Update.Step);
        Assert.Empty(update.Started);
        Assert.False(closed);   // it says the rest itself
        Assert.False(w.AGetNew.IsEnabled);
        Assert.StartsWith("Downloading version 0.9.2", w.ANewState.Text, StringComparison.Ordinal);
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (w.ANewRow.Visibility, w.ANewMark.Visibility));   // nothing has gone well or wrong yet: no shape
        w.Close();
    });

    [Fact]
    public void ACopyThatCannotUpdateItselfGetsThePageFromAbout() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn(newest: "0.9.2");
        update.CanInstall = false;
        int opened = 0;
        PjAbout w = About(update, () => opened++);
        PressCheck(w);
        Assert.Equal("Get newer version 0.9.2", w.AGetNew.Content);
        Assert.Equal("Opens the download page in your browser.", AutomationProperties.GetHelpText(w.AGetNew));
        Click(w.AGetNew);
        Assert.Equal((1, 0), (opened, update.Downloads));
        w.Close();
    });

    [Fact]
    public void AboutInstallsAnUpdateThatWaits() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Ready);
        PjAbout w = About(update);
        Assert.Equal("Update to 0.9.1", w.AGetNew.Content);
        Assert.Equal("Opens setup.", AutomationProperties.GetHelpText(w.AGetNew));
        Click(w.AGetNew);
        Assert.True(Sta.Until(() => update.Update.Step == UpdateStep.SetupOpen));
        Assert.Equal(1, update.Downloads);   // not downloaded again
        Assert.Single(update.Started);
    });

    [Theory]
    [InlineData("0.9.2", true, false)]
    [InlineData("0.9.2", false, false)]
    [InlineData("0.9.0", true, false)]
    [InlineData("0.9.0", false, false)]
    [InlineData("0.9.2", true, true)]
    [InlineData("0.9.2", false, true)]   // on a small screen About scrolls, and its scrolling area takes the keyboard from the button while it asks
    [InlineData("0.9.0", true, true)]
    [InlineData("0.9.0", false, true)]
    [InlineData("installed", true, false)]
    [InlineData("installed", false, false)]
    [InlineData("installed", false, true)]
    public void AboutKeepsKeyboardWherePersonPutIt(string found, bool moved, bool small) => Sta.Run(() =>
    {
        TaskCompletionSource answer = new();
        using UpdateStandIn update = PjUpdates.StandIn(newest: found == "installed" ? "0.9.1" : found);
        if (found == "installed") { update.Installed = "0.9.1"; }   // another account updated the app
        update.Answering = answer.Task;
        PjAbout w = About(update);
        using IDisposable screen = Sgc.Shell.ScrollAccess.UseWorkArea(_ => new Rect(-20000, -20000, 1366, small ? 500 : 2000));
        (w.WindowStartupLocation, w.Left, w.Top, w.ShowActivated, w.ShowInTaskbar) = (WindowStartupLocation.Manual, -20000, -20000, false, false);
        w.Show();   // off screen: only a control on show can take the keyboard
        w.UpdateLayout();
        Assert.True(Sta.Until(() => w.AScroll.Focusable == small));   // it takes the keyboard only while there is something to scroll
        FocusManager.SetFocusedElement(w, w.ACheckNew);
        Task checking = w.CheckNewAsync();
        // WPF takes the keyboard off a button that can no longer be pressed, a moment later; a person may have put it elsewhere meanwhile
        Assert.True(Sta.Until(() => Keyboard.FocusedElement != w.ACheckNew));
        if (small) { Assert.True(Sta.Until(() => FocusManager.GetFocusedElement(w) == w.AScroll)); }
        if (moved) { FocusManager.SetFocusedElement(w, w.AClose); }
        answer.SetResult();
        Assert.True(Sta.Until(() => checking.IsCompleted));
        UIElement expected = moved ? w.AClose : found switch { "0.9.2" => w.AGetNew, "installed" => w.AOpenNew, _ => w.ACheckNew };
        Assert.Same(expected, FocusManager.GetFocusedElement(w));
        w.Close();
    });

    [Fact]
    public void TheUpdateButtonSitsBesideTheVersion() => Sta.Run(() =>
    {
        // the two versions are read together: version, then what gets the newer one, on one line of the band, and under it what came of a press
        using UpdateStandIn update = PjUpdates.StandIn();
        PjAbout w = About(update);
        UIElement[] line = [w.AVersion, w.ACheckNew, w.AGetNew, w.AOpenNew], under = [w.AVersionRow, w.ANewRow, w.AOpenPage, w.ACancel];
        Assert.Equal(line, w.AVersionRow.Children.Cast<UIElement>());
        Assert.Equal(under, Assert.IsType<StackPanel>(w.AVersionRow.Parent).Children.Cast<UIElement>());
        Looks.ShowOutOfSight(w);
        Rect version = Looks.Placed(w.AVersion, w.AScroll), press = Looks.Placed(w.ACheckNew, w.AScroll);
        Assert.True(version.Right < press.Left && version.Top > press.Top && version.Bottom < press.Bottom, $"{version} and {press}: not one line");
        Assert.Same(w.FindResource("Brand.Style.Button.Link"), w.AOpenPage.Style);   // it opens the browser
        Assert.Equal(Sgc.Shell.Design.LinkSignKind.OpensOutside, Sgc.Shell.Design.LinkSign.GetKind(w.AOpenPage));
        w.Close();
    });

    [Fact]
    public void TheMarkOnTheBandTakesTheBandsColours() => Sta.Run(() =>
    {
        // the band has its own colours: the check's mark sits on it, the problem mark under it does not
        using UpdateStandIn update = PjUpdates.StandIn();
        PjAbout w = About(update);
        Assert.Equal((true, false), (w.ANewMark.OnHeader, w.AProblemMark.OnHeader));
        w.Close();
    });

    [Fact]
    public void AboutSaysThisIsTheNewestWhenNothingNewerIsOut() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn(newest: "0.9.0");
        PjAbout w = About(update);
        PressCheck(w);
        Assert.Equal(PjAbout.NewestText, w.ANewState.Text);
        Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AOpenPage.Visibility);
        w.Close();
    });

    [Fact]
    public void ACopyThatFindsNothingOutSaysItCouldNotCheck() => Sta.Run(() =>
    {
        // the copy the other window tests use, whose own version is not known: it cannot tell whether anything is newer
        Sta.UseDispatcherContext();
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true, PjUpdates.None());
        PressCheck(w);
        Assert.Equal(PjAbout.CouldNotCheckText, w.ANewState.Text);
        w.Close();
    });

    [Fact]
    public void AnOlderCopyThatStillRunsOpensTheNewOne() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.Installed = "0.9.1";
        PjAbout w = About(update);
        Looks.ShowOutOfSight(w);
        int opened = 0;
        w.OpenNewVersion = () => opened++;
        PressCheck(w);
        Assert.Equal("A newer Puddle Jumper is installed. Open it to make changes.", w.ANewState.Text);
        Assert.Equal((Visibility.Visible, "Open the new version"), (w.AOpenNew.Visibility, w.AOpenNew.Content));
        Assert.Same(w.FindResource("Brand.Style.Button.Header.Primary"), w.AOpenNew.Style);   // the one blue button is what this copy needs
        Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.AClose.Style);
        Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AOpenPage.Visibility);
        Assert.Equal(0, opened);
        Click(w.AOpenNew);
        Assert.Equal(1, opened);
        update.Newest = null;
        PressCheck(w);   // no other answer has it
        Assert.Equal((Visibility.Collapsed, Visibility.Visible), (w.AOpenNew.Visibility, w.AOpenPage.Visibility));
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AClose.Style);
        w.Close();
    });

    [Fact]
    public void AWithdrawnCopyIsToldSoAndNeverThatItIsTheNewest() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn(newest: "0.8.9");
        update.Withdrawn = true;
        PjAbout w = About(update);
        PressCheck(w);
        Assert.Equal("This version was withdrawn.", w.ANewState.Text);
        Assert.Equal(Visibility.Collapsed, w.AOpenNew.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
        Assert.Equal(Visibility.Visible, w.AOpenPage.Visibility);
        update.Newest = "0.9.1";
        PressCheck(w);   // a newer one is what helps
        Assert.Equal("Update to 0.9.1", w.AGetNew.Content);
        w.Close();
    });

    [Fact]
    public void OneButtonInAboutIsBlueAndACopyThatCannotStartSetupIsSentToThePage() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        PjAbout w = About(update);
        Looks.ShowOutOfSight(w);   // a button in the banner has no style before the banner is made
        object Style(string key) => w.FindResource("Brand.Style.Button." + key);
        Assert.Same(Style("Primary"), w.AClose.Style);
        update.GoTo(UpdateStep.Found);
        Assert.Same(Style("Header.Primary"), w.AGetNew.Style);
        Assert.Same(Style("Secondary"), w.AClose.Style);
        Assert.Equal(Visibility.Collapsed, w.ANewRow.Visibility);   // the button says it all
        update.GoTo(UpdateStep.Downloading);
        Assert.Same(Style("Primary"), w.AClose.Style);   // the other is off
        update.GoTo(UpdateStep.NotStarted);
        Assert.Equal("Get newer version 0.9.1", w.AGetNew.Content);   // not "Update to", which it can no longer do
        Assert.Equal("Opens the download page in your browser.", AutomationProperties.GetHelpText(w.AGetNew));
        Assert.Equal("The update did not start.", w.ANewState.Text);
        Assert.Equal((Visibility.Visible, SummaryLevel.Problem), (w.ANewMark.Visibility, w.ANewMark.Level));
        w.Close();
    });

    [Fact]
    public void AScreenReaderHearsTheStepsOfTheUpdateAndNoPercentages() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Found);
        PjAbout w = About(update);
        Looks.ShowOutOfSight(w);
        FocusManager.SetFocusedElement(w, w.AGetNew);
        List<(string Text, object Keyboard)> said = [];
        using IDisposable watch = Sgc.Shell.LiveRegion.Watch(e =>
        {
            if (e == w.ANewState) { said.Add((w.ANewState.Text, FocusManager.GetFocusedElement(w))); }
        });
        Click(w.AGetNew);
        Assert.True(Sta.Until(() => update.Downloads == 1));
        // the pressed button is off, so the keyboard is on Close, and was before the sentence: the button said after it would cut it short
        Assert.Equal(("Downloading version 0.9.1…", (object)w.AClose), Assert.Single(said));
        update.Come(10);
        update.Come(40);
        Assert.EndsWith(" 40%", w.ANewState.Text, StringComparison.Ordinal);
        _ = Assert.Single(said);
        update.End(UpdateStep.Ready);
        Assert.Equal(["Downloading version 0.9.1…", "Version 0.9.1 is ready to install."], said.Select(s => s.Text));
        w.Close();
    });

    [Fact]
    public void AboutsButtonIsOffWhileTheUpdateIsOnItsWay() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Downloading);
        PjAbout w = About(update);
        Assert.Equal("Update to 0.9.1", w.AGetNew.Content);
        Assert.False(w.AGetNew.IsEnabled);
        update.Update.Cancel();
        Assert.True(Sta.Until(() => w.AGetNew.IsEnabled));
        w.Close();
    });

    [Theory]
    [InlineData("no answer")]
    [InlineData("an error")]
    public void AboutSaysPlainlyWhenItCouldNotCheckAndOffersThePage(string why) => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        if (why == "no answer") { update.Newest = null; }
        if (why == "an error") { update.Answering = Task.FromException(new InvalidOperationException()); }
        int opened = 0;
        PjAbout w = About(update, () => opened++);
        PressCheck(w);
        Assert.Equal(PjAbout.CouldNotCheckText, w.ANewState.Text);
        Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
        Assert.Equal(Visibility.Visible, w.AOpenPage.Visibility);
        Assert.Equal("Open the download page", w.AOpenPage.Content);
        Assert.Equal("Opens in your browser.", AutomationProperties.GetHelpText(w.AOpenPage));
        Click(w.AOpenPage);
        Assert.Equal((1, 0), (opened, update.Downloads));
        (update.Newest, update.Answering) = ("0.9.0", Task.CompletedTask);
        PressCheck(w);   // the next press can still find out
        Assert.Equal(PjAbout.NewestText, w.ANewState.Text);
        Assert.Equal(Visibility.Collapsed, w.AOpenPage.Visibility);
        w.Close();
    });

    [Fact]
    public void AboutPutsAShapeBesideWhatTheCheckCameTo() => Sta.Run(() =>
    {
        // never by words alone or colour alone: no shape while it asks, a disc for "newest", a diamond for "could not check"
        TaskCompletionSource answer = new();
        using UpdateStandIn update = PjUpdates.StandIn(newest: "0.9.0");
        update.Answering = answer.Task;
        PjAbout w = About(update);
        Assert.Equal(Visibility.Collapsed, w.ANewRow.Visibility);
        Click(w.ACheckNew);
        Assert.Equal(Visibility.Visible, w.ANewRow.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ANewMark.Visibility);
        answer.SetResult();
        Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled && w.ANewState.Text != PjAbout.CheckingText));
        Assert.Equal((Visibility.Visible, SummaryLevel.Good), (w.ANewMark.Visibility, w.ANewMark.Level));
        update.Newest = null;
        PressCheck(w);
        Assert.Equal(PjAbout.CouldNotCheckText, w.ANewState.Text);
        Assert.Equal(SummaryLevel.Problem, w.ANewMark.Level);
        Assert.Equal(Visibility.Visible, w.ANewRow.Visibility);
        w.Close();
    });

    [Fact]
    public void AboutAsksOnceAtATimeAndSaysItIsChecking() => Sta.Run(() =>
    {
        TaskCompletionSource answer = new();
        using UpdateStandIn update = PjUpdates.StandIn();
        update.Answering = answer.Task;
        PjAbout w = About(update);
        Task first = w.CheckNewAsync();
        Assert.Equal(PjAbout.CheckingText, w.ANewState.Text);
        Assert.False(w.ACheckNew.IsEnabled);
        Assert.True(w.CheckNewAsync().IsCompleted);   // a second press asks nothing
        Assert.False(first.IsCompleted);
        update.Newest = null;
        answer.SetResult();
        Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled));
        w.Close();
    });

    [Fact]
    public void AboutOpensWithTheButtonForAVersionFoundBefore() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn(newest: "0.9.3");
        update.GoTo(UpdateStep.Found);
        PjAbout w = About(update);
        Assert.Equal(Visibility.Visible, w.AGetNew.Visibility);
        Assert.Equal("Update to 0.9.3", w.AGetNew.Content);
        Assert.Equal(Visibility.Collapsed, w.ACheckNew.Visibility);
        w.Close();
    });

    [Fact]
    public void OpenAboutHearsOfNewsUntilClosed() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        PjAbout w = About(update);
        _ = update.Check();   // the timed check, while About is open
        Assert.Equal("Update to 0.9.1", w.AGetNew.Content);
        Assert.Equal(Visibility.Visible, w.AGetNew.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ACheckNew.Visibility);
        w.Close();
        update.Newest = "0.9.2";
        Assert.Equal(UpdateAnswer.Newer, update.Check());
        Assert.Equal("Update to 0.9.1", w.AGetNew.Content);   // a closed window is not told
    });

    // --- the main window's line and the tray ---

    // the line keeps a size and its unit, and its last two words, together
    private static string Said(PjWindow w) => w.AStrip.Line.Text.Text.Replace('\u00A0', ' ');

    [Fact]
    public void TheMainWindowShowsTheLineOnceANewerVersionIsFound() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        using ReleaseNews news = new(update.Update);
        PjWindow w = new(new ProxyStatus(), news) { OpenDownloadPage = () => Assert.Fail("the page was opened") };
        try
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, BrokerOk = true, BridgeOk = true }, DateTimeOffset.Now);   // while nothing is known of sharing, or something is wrong, it waits
            Assert.Equal(Visibility.Collapsed, w.AStrip.Visibility);
            _ = update.Check();
            Assert.Equal(Visibility.Visible, w.AStrip.Visibility);
            Assert.Equal("Version 0.9.1 is out (59 MB).", Said(w));
            Assert.Equal("Update", w.AStrip.Line.First.Content);
            Assert.Equal(0, update.Downloads);   // only on the person's click
            PjUpdates.Settle();
            Click(w.AStrip.Line.First);
            Assert.True(Sta.Until(() => update.Downloads == 1));
        }
        finally
        {
            w.Close();
        }
        Assert.Equal(UpdateStep.Downloading, update.Update.Step);   // closing the window lets it go on
        string last = Said(w);
        update.Come(50);
        Assert.True(Sta.Until(() => update.Update.Percent == 50));
        Assert.Equal(last, Said(w));   // a closed window has let go of it
    });

    [Fact]
    public void ACopyThatCannotUpdateItselfGetsThePageFromTheLine() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.PageOnly);
        using ReleaseNews news = new(update.Update);
        int opened = 0;
        PjWindow w = new(new ProxyStatus(), news) { OpenDownloadPage = () => opened++ };
        try
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, BrokerOk = true, BridgeOk = true }, DateTimeOffset.Now);   // while nothing is known of sharing, or something is wrong, it waits
            Assert.Equal("Version 0.9.1 is out.", Said(w));
            Assert.Equal("Download page", w.AStrip.Line.First.Content);
            PjUpdates.Settle();
            Click(w.AStrip.Line.First);
            Assert.Equal((1, 0), (opened, update.Downloads));
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void ADownloadPageThatDoesNotOpenIsSaidInTheLineEachTime() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.PageOnly);
        using ReleaseNews news = new(update.Update);
        PjWindow w = new(new ProxyStatus(), news) { OpenDownloadPage = () => throw new InvalidOperationException("no browser") };
        try
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, BrokerOk = true, BridgeOk = true }, DateTimeOffset.Now);
            Looks.ShowOutOfSight(w);
            List<UIElement> said = [];
            using IDisposable listening = LiveRegion.Watch(said);
            // the line is said once as its window opens
            Assert.True(Sta.Until(() => said.Contains(w.AStrip.Line.Text)));
            said.Clear();
            for (int tries = 1; tries <= 3; tries++)
            {
                PjUpdates.Settle();
                Click(w.AStrip.Line.First);
                Assert.Equal("The download page did not open.", Said(w));
                Assert.Equal(tries, said.Count(e => ReferenceEquals(e, w.AStrip.Line.Text)));
            }
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void LaterLeavesTheKeyboardWhereAnEnterHeldDownStopsNothing() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Found);
        using ReleaseNews news = new(update.Update);
        PjWindow w = new(new ProxyStatus(), news);
        try
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, BrokerOk = true, BridgeOk = true }, DateTimeOffset.Now);   // while nothing is known of sharing, or something is wrong, it waits
            Looks.ShowOutOfSight(w);
            FocusManager.SetFocusedElement(w, w.AStrip.Line.Second);
            PjUpdates.Settle();
            Click(w.AStrip.Line.Second);
            Assert.Same(w.AAction, Looks.Focused(w));   // the window's button; the library passes over the repeats of a key that is still held (NoticeLineTests)
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void LaterPutsTheLineAwayUntilANewerVersionIsFound() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Found);
        using ReleaseNews news = new(update.Update);
        PjWindow w = new(new ProxyStatus(), news);
        try
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, BrokerOk = true, BridgeOk = true }, DateTimeOffset.Now);   // while nothing is known of sharing, or something is wrong, it waits
            Assert.Equal("Later", w.AStrip.Line.Second.Content);
            PjUpdates.Settle();
            Click(w.AStrip.Line.Second);
            Assert.Equal(Visibility.Collapsed, w.AStrip.Visibility);
            Assert.Equal(V("0.9.1"), news.Update.Version);   // About still knows it
        }
        finally
        {
            w.Close();
        }
        PjWindow again = new(new ProxyStatus(), news);
        try
        {
            again.Apply(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, BrokerOk = true, BridgeOk = true }, DateTimeOffset.Now);
            Assert.Equal(Visibility.Collapsed, again.AStrip.Visibility);   // a window opened later keeps it away
            update.Newest = "0.9.2";
            _ = update.Check();
            Assert.Equal(Visibility.Visible, again.AStrip.Visibility);
            Assert.Equal("Version 0.9.2 is out (59 MB).", Said(again));
        }
        finally
        {
            again.Close();
        }
    });

    [Fact]
    public void TheTraySaysWhatIsOutAndWhereToGetIt()
    {
        Assert.Equal("Puddle Jumper 0.9.1 is out: open Puddle Jumper to get it.", App.TrayNewer(V("0.9.1")));   // one sentence, as every notification is (DESIGN_SYSTEM section 8)
        Assert.Equal("Puddle Jumper 0.9.1 is ready: open Puddle Jumper to install it.", App.TrayReady(V("0.9.1")));
    }

    [Fact]
    public void TheDownloadPageIsAFixedAddress()
    {
        Assert.Equal("https://github.com/sgc-labs/PuddleJumper/releases", RefusalFixes.DownloadPage);
        Assert.Equal(RefusalFixes.DownloadPage, RefusalFixes.InstallAgain.Target);
    }

    // --- what an update left ---

    private static async Task<(int Tried, List<TimeSpan> Waits, List<string> Logged)> Leftovers(Func<int, bool> remove, CancellationToken ending = default)
    {
        int tried = 0;
        List<TimeSpan> waits = [];
        List<string> logged = [];
        Task? run = UpdateLeftovers.Start(true, () => remove(++tried), (wait, cancel) => { waits.Add(wait); return Task.Delay(0, cancel); }, logged.Add, ending);
        Assert.NotNull(run);
        await run.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
        return (tried, waits, logged);
    }

    [Fact]
    public void OnlyTheInstalledCopyRemovesWhatAnUpdateLeft() =>
        Assert.Null(UpdateLeftovers.Start(false, () => throw new InvalidOperationException(), (_, _) => Task.CompletedTask, _ => { }, CancellationToken.None));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 3)]   // the setup that installed this copy was still closing
    [InlineData(99, 7)]   // an hour, then the next start
    public async Task WhatAnUpdateLeftIsTriedUntilItIsGone(int goesAt, int tries)
    {
        (int tried, List<TimeSpan> waits, List<string> logged) = await Leftovers(n => n >= goesAt);
        Assert.Equal(tries, tried);
        Assert.Equal(tries - 1, waits.Count);
        Assert.All(waits, w => Assert.Equal(TimeSpan.FromMinutes(10), w));
        Assert.Empty(logged);
    }

    [Fact]
    public async Task ARemovalThatGoesWrongIsLoggedAndEndsQuietly()
    {
        (int tried, _, List<string> logged) = await Leftovers(_ => throw new InvalidOperationException("odd"));
        Assert.Equal(1, tried);
        Assert.Contains("odd", Assert.Single(logged), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EndingTheAppEndsTheRemoval()
    {
        using CancellationTokenSource ending = new();
        (int tried, _, List<string> logged) = await Leftovers(_ => { ending.Cancel(); return false; }, ending.Token);
        Assert.Equal(1, tried);
        Assert.Empty(logged);
    }
}
