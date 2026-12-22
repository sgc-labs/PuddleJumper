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
using Sgc.TestSupport;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Telling people when a newer Puddle Jumper is out: the person's choice, kept in their part of the registry; the news shared by the timed check, About's
/// button, the main window's card and the tray; the timed check's timing and its switch; About's button and what it says. No test reaches the internet: the
/// list of releases is always a stand-in.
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
    public void OnlyAVersionNewerThanThisAndAnySeenIsNews()
    {
        ReleaseNews news = new(V("0.9.1"));
        int told = 0;
        news.Found += (_, _) => told++;
        Assert.False(news.Offer(null));                  // could not check
        Assert.False(news.Offer(V("0.9.0")));            // older
        Assert.False(news.Offer(V("0.9.1")));            // the same
        Assert.False(news.Offer(V("0.9.1-beta")));       // this version's own pre-release is older
        Assert.Null(news.Newer);
        Assert.True(news.Offer(V("0.9.2")));
        Assert.Equal("0.9.2", news.Newer?.Text);
        Assert.False(news.Offer(V("0.9.2")));            // told once
        Assert.False(news.Offer(V("0.9.1")));
        Assert.True(news.Offer(V("1.0.0")));
        Assert.Equal(2, told);
    }

    [Fact]
    public void APreReleaseOfTheNextVersionIsNewerThanThisOne()
    {
        ReleaseNews news = new(V("0.9.0"));
        Assert.True(news.Offer(V("0.9.1-rc.1")));
        Assert.True(news.Offer(V("0.9.1")));   // and the release itself after it
    }

    [Fact]
    public void UnknownOwnVersionIsNeverToldOfNewer()
    {
        ReleaseNews news = new(null);
        Assert.False(news.Offer(V("9.9.9")));
        Assert.Null(news.Newer);
    }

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
        ReleaseNews news = new(V("0.9.0"));
        using ReleaseWatch watch = new(news, () => true, _ => { clock.Asked++; return Task.FromResult<ReleaseVersion?>(V("0.9.1")); }, clock.Wait, new Random(7));
        Task running = watch.RunAsync();
        Assert.Equal(4, clock.Waits.Count);   // three checks, and the wait for the fourth
        Assert.Equal(3, clock.Asked);
        Assert.InRange(clock.Waits[0], ReleaseWatch.FirstFrom, ReleaseWatch.FirstTo);
        foreach (TimeSpan wait in clock.Waits.Skip(1)) { Assert.InRange(wait, ReleaseWatch.EveryFrom, ReleaseWatch.EveryTo); }
        Assert.Equal(TimeSpan.FromMinutes(5), ReleaseWatch.FirstFrom);
        Assert.Equal(TimeSpan.FromHours(6), ReleaseWatch.FirstTo);
        Assert.Equal(TimeSpan.FromHours(20), ReleaseWatch.EveryFrom);
        Assert.Equal(TimeSpan.FromHours(28), ReleaseWatch.EveryTo);
        Assert.Equal("0.9.1", news.Newer?.Text);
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
        ReleaseNews news = new(V("0.9.0"));
        using ReleaseWatch watch = new(news, () => allowed[read++], _ => { clock.Asked++; return Task.FromResult<ReleaseVersion?>(null); }, clock.Wait, new Random(1));
        _ = watch.RunAsync();
        Assert.Equal(3, read);
        Assert.Equal(1, clock.Asked);   // only the round where it was on
    }

    [Fact]
    public void AFailedCheckIsQuietlyTriedAgain()
    {
        Clock clock = new() { Rounds = 3 };
        ReleaseNews news = new(V("0.9.0"));
        int told = 0;
        news.Found += (_, _) => told++;
        int round = 0;
        using ReleaseWatch watch = new(news, () => true, _ => ++round switch
        {
            1 => throw new InvalidOperationException("odd"),
            2 => Task.FromException<ReleaseVersion?>(new OperationCanceledException()),   // a time limit, not the app stopping
            _ => Task.FromResult<ReleaseVersion?>(V("0.9.3")),
        }, clock.Wait, new Random(2));
        Task running = watch.RunAsync();
        Assert.Equal(3, round);
        Assert.Equal(1, told);
        Assert.False(running.IsCompleted);   // still waiting for the next
    }

    [Fact]
    public void TheRandomTimeIsSpreadAcrossTheWholeWindow()
    {
        using ReleaseWatch watch = new(new ReleaseNews(V("0.9.0")), () => false, _ => Task.FromResult<ReleaseVersion?>(null), (_, _) => Task.CompletedTask, new Random(3));
        TimeSpan[] times = [.. Enumerable.Range(0, 2000).Select(_ => watch.Between(ReleaseWatch.EveryFrom, ReleaseWatch.EveryTo))];
        Assert.All(times, t => Assert.InRange(t, ReleaseWatch.EveryFrom, ReleaseWatch.EveryTo));
        Assert.True(times.Min() < TimeSpan.FromHours(20.5));
        Assert.True(times.Max() > TimeSpan.FromHours(27.5));
    }

    // --- About's button ---

    private static PjAbout About(Func<CancellationToken, Task<ReleaseVersion?>> check, ReleaseNews? news = null, Action? open = null) =>
        new(_ => null, Path.GetTempPath()) { CheckReleases = check, News = news ?? new ReleaseNews(V("0.9.0")), OpenDownloadPage = open ?? (() => { }) };

    [Fact]
    public void AboutHasTheButtonAndNothingIsSaidUntilItIsPressed() => Sta.Run(() =>
    {
        PjAbout w = About(_ => Task.FromResult<ReleaseVersion?>(null));
        Assert.Equal("Check for a newer version", w.ACheckNew.Content);
        Assert.Equal("Asks GitHub, which sees your internet address. Nothing is downloaded.", AutomationProperties.GetHelpText(w.ACheckNew));
        Assert.Equal(Visibility.Collapsed, w.ANewState.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
        w.Close();
    });

    [Fact]
    public void AboutSwapsTheCheckForTheGetButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int opened = 0;
        ReleaseNews news = new(V("0.9.0"));
        PjAbout w = About(_ => Task.FromResult<ReleaseVersion?>(V("0.9.2")), news, () => opened++);
        Click(w.ACheckNew);
        Assert.True(Sta.Until(() => w.AGetNew.Visibility == Visibility.Visible));
        Assert.Equal("Get newer version 0.9.2", w.AGetNew.Content);
        Assert.Equal("Opens in your browser.", AutomationProperties.GetHelpText(w.AGetNew));
        Assert.Equal(Visibility.Collapsed, w.ACheckNew.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ANewState.Visibility);   // the button says it
        Assert.Equal("0.9.2", news.Newer?.Text);   // the main window and the tray hear of it too
        Click(w.AGetNew);
        Assert.Equal(1, opened);
        w.Close();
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
    public void AboutKeepsKeyboardWherePersonPutIt(string found, bool moved, bool small) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TaskCompletionSource<ReleaseVersion?> answer = new();
        PjAbout w = About(_ => answer.Task);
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
        answer.SetResult(V(found));
        Assert.True(Sta.Until(() => checking.IsCompleted));
        UIElement expected = moved ? w.AClose : found == "0.9.2" ? w.AGetNew : w.ACheckNew;
        Assert.Same(expected, FocusManager.GetFocusedElement(w));
        w.Close();
    });

    [Fact]
    public void GetNewerButtonSitsUnderTheVersion() => Sta.Run(() =>
    {
        // the two versions are read together: version, then what gets the newer one, in the banner
        PjAbout w = About(_ => Task.FromResult<ReleaseVersion?>(null));
        StackPanel actions = Assert.IsType<StackPanel>(w.AVersion.Parent);
        Assert.Equal(new UIElement[] { w.AVersion, w.ACheckNew, w.AGetNew, w.ANewRow }, actions.Children.Cast<UIElement>());
        w.Close();
    });

    [Fact]
    public void TheMarkOnTheBandTakesTheBandsColours() => Sta.Run(() =>
    {
        // the band is dark in every theme: the check's mark sits on it, the problem mark under it does not
        PjAbout w = About(_ => Task.FromResult<ReleaseVersion?>(null));
        Assert.Equal((true, false), (w.ANewMark.OnHeader, w.AProblemMark.OnHeader));
        w.Close();
    });

    [Fact]
    public void AboutSaysThisIsTheNewestWhenNothingNewerIsOut() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjAbout w = About(_ => Task.FromResult<ReleaseVersion?>(V("0.9.0")));
        Click(w.ACheckNew);
        Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled && w.ANewState.Text != PjAbout.CheckingText));
        Assert.Equal(PjAbout.NewestText, w.ANewState.Text);
        Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
        w.Close();
    });

    [Fact]
    public void AboutWithoutItsOwnVersionSaysItCouldNotCheck() => Sta.Run(() =>
    {
        // a copy whose own version cannot be read cannot tell whether what GitHub lists is newer: it could not check
        Sta.UseDispatcherContext();
        PjAbout w = About(_ => Task.FromResult<ReleaseVersion?>(V("0.9.2")), new ReleaseNews(running: null));
        Click(w.ACheckNew);
        Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled && w.ANewState.Text != PjAbout.CheckingText));
        Assert.Equal(PjAbout.CouldNotCheckText, w.ANewState.Text);
        Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
        w.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AboutSaysPlainlyWhenItCouldNotCheck(bool throws) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjAbout w = About(_ => throws ? Task.FromException<ReleaseVersion?>(new InvalidOperationException()) : Task.FromResult<ReleaseVersion?>(null));
        Click(w.ACheckNew);
        Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled && w.ANewState.Text != PjAbout.CheckingText));
        Assert.Equal(PjAbout.CouldNotCheckText, w.ANewState.Text);
        Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
        w.Close();
    });

    [Fact]
    public void AboutPutsAShapeBesideWhatTheCheckCameTo() => Sta.Run(() =>
    {
        // never by words alone or colour alone: a ring while it asks, a disc for "newest", a triangle for "could not check"
        Sta.UseDispatcherContext();
        TaskCompletionSource<ReleaseVersion?> answer = new();
        PjAbout w = About(_ => answer.Task);
        Assert.Equal(Visibility.Collapsed, w.ANewRow.Visibility);
        Click(w.ACheckNew);
        Assert.Equal(Visibility.Visible, w.ANewRow.Visibility);
        Assert.Equal(SummaryLevel.Paused, w.ANewMark.Level);
        answer.SetResult(V("0.9.0"));
        Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled && w.ANewState.Text != PjAbout.CheckingText));
        Assert.Equal(SummaryLevel.Good, w.ANewMark.Level);
        w.Close();
        PjAbout failed = About(_ => Task.FromResult<ReleaseVersion?>(null));
        Click(failed.ACheckNew);
        Assert.True(Sta.Until(() => failed.ACheckNew.IsEnabled && failed.ANewState.Text != PjAbout.CheckingText));
        Assert.Equal(PjAbout.CouldNotCheckText, failed.ANewState.Text);
        Assert.Equal(SummaryLevel.Warning, failed.ANewMark.Level);
        Assert.Equal(Visibility.Visible, failed.ANewRow.Visibility);
        failed.Close();
    });

    [Fact]
    public void AboutAsksOnceAtATimeAndSaysItIsChecking() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TaskCompletionSource<ReleaseVersion?> answer = new();
        int asked = 0;
        PjAbout w = About(_ => { asked++; return answer.Task; });
        Click(w.ACheckNew);
        Assert.Equal(PjAbout.CheckingText, w.ANewState.Text);
        Assert.False(w.ACheckNew.IsEnabled);
        Click(w.ACheckNew);
        Assert.Equal(1, asked);
        answer.SetResult(null);
        Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled));
        w.Close();
    });

    [Fact]
    public void AboutOpensWithGetButtonForAVersionFoundBefore() => Sta.Run(() =>
    {
        ReleaseNews news = new(V("0.9.0"));
        Assert.True(news.Offer(V("0.9.3")));
        PjAbout w = About(_ => Task.FromResult<ReleaseVersion?>(null), news);
        Assert.Equal(Visibility.Visible, w.AGetNew.Visibility);
        Assert.Equal("Get newer version 0.9.3", w.AGetNew.Content);
        Assert.Equal(Visibility.Collapsed, w.ACheckNew.Visibility);
        w.Close();
    });

    [Fact]
    public void OpenAboutHearsOfNewsUntilClosed() => Sta.Run(() =>
    {
        ReleaseNews news = new(V("0.9.0"));
        PjAbout w = About(_ => Task.FromResult<ReleaseVersion?>(null), news);
        Assert.True(news.Offer(V("0.9.1")));
        Assert.Equal("Get newer version 0.9.1", w.AGetNew.Content);
        Assert.Equal(Visibility.Visible, w.AGetNew.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ACheckNew.Visibility);
        w.Close();
        Assert.True(news.Offer(V("0.9.2")));
        Assert.Equal("Get newer version 0.9.1", w.AGetNew.Content);   // a closed window is not told
    });

    // --- the main window's card and the tray ---

    [Fact]
    public void TheMainWindowShowsTheCardOnceANewerVersionIsFound() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ReleaseNews news = new(V("0.9.0"));
        PjWindow w = new(new ProxyStatus(), news);
        int opened = 0;
        w.OpenDownloadPage = () => opened++;
        try
        {
            Assert.Equal(Visibility.Collapsed, w.ARelease.Visibility);
            Assert.True(news.Offer(V("0.9.1")));
            Assert.Equal(Visibility.Visible, w.ARelease.Visibility);
            Assert.Equal("Puddle Jumper 0.9.1 is out.", w.AReleaseText.Text);
            Assert.Equal("Open the download page", w.AReleaseGet.Content);
            Assert.Equal(PjWindow.DownloadPageHelp, AutomationProperties.GetHelpText(w.AReleaseGet));
            Click(w.AReleaseGet);
            Assert.Equal(1, opened);
            Assert.True(news.Offer(V("0.9.2")));
            Assert.Equal("Puddle Jumper 0.9.2 is out.", w.AReleaseText.Text);
        }
        finally
        {
            w.Close();
        }
        Assert.True(news.Offer(V("0.9.3")));   // a closed window has let go of the news: nothing is said into it
    });

    [Fact]
    public void LaterPutsTheCardAwayUntilANewerVersionIsFound() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ReleaseNews news = new(V("0.9.0"));
        Assert.True(news.Offer(V("0.9.1")));
        PjWindow w = new(new ProxyStatus(), news);
        try
        {
            Assert.Equal("Later", w.AReleaseLater.Content);
            Looks.ShowOutOfSight(w);
            Assert.True(w.AReleaseLater.Focus());
            Click(w.AReleaseLater);
            Assert.Same(w.AAbout, Looks.Focused(w));   // not Start or Stop: Enter held down on Later would press it
            Assert.Equal(Visibility.Collapsed, w.ARelease.Visibility);
            Assert.False(news.NoteWanted);
            Assert.Equal(V("0.9.1"), news.Newer);   // About and the tray still know it
        }
        finally
        {
            w.Close();
        }
        PjWindow again = new(new ProxyStatus(), news);
        try
        {
            Assert.Equal(Visibility.Collapsed, again.ARelease.Visibility);   // a window opened later keeps it away
            Assert.True(news.Offer(V("0.9.2")));
            Assert.Equal(Visibility.Visible, again.ARelease.Visibility);
            Assert.Equal("Puddle Jumper 0.9.2 is out.", again.AReleaseText.Text);
        }
        finally
        {
            again.Close();
        }
    });

    [Fact]
    public void AWindowMadeAfterTheNewsShowsTheCardFromTheStart() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ReleaseNews news = new(V("0.9.0"));
        Assert.True(news.Offer(V("0.9.1")));
        PjWindow w = new(new ProxyStatus(), news);
        try
        {
            Assert.Equal(Visibility.Visible, w.ARelease.Visibility);
            Assert.Equal("Puddle Jumper 0.9.1 is out.", w.AReleaseText.Text);
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void TheTraySaysWhatIsOutAndWhereToGetIt()
    {
        Assert.Equal("Puddle Jumper 0.9.1 is out: open Puddle Jumper to get it.", App.TrayNewer(V("0.9.1")));   // one sentence, as every notification is (DESIGN_SYSTEM section 8)
    }

    [Fact]
    public void TheCardsButtonAndAboutsOpenTheFixedDownloadPage()
    {
        Assert.Equal("https://github.com/sgc-labs/PuddleJumper/releases", RefusalFixes.DownloadPage);
        Assert.Equal(RefusalFixes.DownloadPage, RefusalFixes.InstallAgain.Target);
    }
}
