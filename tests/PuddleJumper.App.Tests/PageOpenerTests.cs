// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Pages that Windows is slow to open: the window stays alive, a second press opens nothing twice, and a late answer is not said over
/// something newer.
/// </summary>
public sealed class PageOpenerTests
{
    private static readonly bool[] Either = [true, false];

    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 9, 5, 7, TimeSpan.Zero);

    private static readonly SnowflakeReading Helping =
        new() { State = ProxyState.Running, ClientsNow = 3, NatType = "open", BrokerOk = true, BridgeOk = true };

    /// <summary>Windows, until it is made to answer.</summary>
    private sealed class SlowWindows
    {
        private TaskCompletionSource<bool> _answer = new();

        public int Asked { get; private set; }

        public Task<bool> Ask(Func<bool> opens)
        {
            _ = opens;
            Asked++;
            return _answer.Task;
        }

        public void Answers(bool opened)
        {
            TaskCompletionSource<bool> waiting = _answer;
            _answer = new();
            waiting.SetResult(opened);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }
    }

    private static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>A window with the button that opens this page, and the sentence for a page that did not open.</summary>
    private static (MainWindow Window, ProxyStatus Status, Button Button, string NotOpened) Showing(string page, SlowWindows windows)
    {
        Sta.UseDispatcherContext();
        PcState pc = page switch
        {
            "network" => new() { Offline = true },
            "firewall" => new() { Firewall = FirewallOff.Off },
            "rule" => new() { Blocked = new("A rule", "A rule") },
            _ => PcState.None,
        };
        PcWatch watch = new(_ => pc);
        _ = watch.Look(true, Taken);
        watch.Looking!.Wait();
        ProxyStatus status = new() { Pc = watch };
        MainWindow w = new(status, new ReleaseNews()) { Clock = () => Taken };
        w.Pages.Away = windows.Ask;
        if (page == "security")
        {
            _ = status.NoteProgramBlocked(true);
            w.ApplyView(status.Show(null, Taken));
        }
        else
        {
            w.Apply(page switch
            {
                "download" => new SnowflakeReading { State = ProxyState.Unknown },
                "firewall" => Helping,
                _ => Helping with { ClientsNow = 0, BrokerOk = false },
            }, Taken);
        }
        return (w, status, page == "firewall" ? w.AStrip.Line.First : w.AAction, page switch
        {
            "network" => MainWindow.WindowsSettingsNotOpened,
            "download" => MainWindow.DownloadPageNotOpened,
            _ => MainWindow.SecurityNotOpened,
        });
    }

    public static TheoryData<string> Places => ["network", "firewall", "rule", "download", "security"];

    [Theory]
    [MemberData(nameof(Places))]
    public void WhileWindowsIsSlowTheWindowStaysAliveAndASecondPressOpensNothing(string page) => Sta.Run(() =>
    {
        SlowWindows windows = new();
        (MainWindow w, _, Button button, string notOpened) = Showing(page, windows);
        try
        {
            string line = w.AHero.Line;
            object label = button.Content;
            Click(button);
            Click(button);
            Assert.Equal((1, line, true, false), (windows.Asked, w.AHero.Line, button.IsEnabled, w.IsActing));
            windows.Answers(opened: false);
            Assert.Equal((notOpened, label), (w.AHero.Line, button.Content));
            Click(button);
            Assert.Equal(2, windows.Asked);   // and it can be tried again
            windows.Answers(opened: true);
        }
        finally { w.Close(); }
    });

    [Theory]
    [MemberData(nameof(Places))]
    public void ALateFailureIsNotSaidUnderANewerStateOrANewerNote(string page) => Sta.Run(() =>
    {
        foreach (bool note in Either)
        {
            SlowWindows windows = new();
            (MainWindow w, _, Button button, _) = Showing(page, windows);
            try
            {
                Click(button);
                if (note) { w.Note(MainWindow.StillWorking); }
                else { w.Apply(new SnowflakeReading { State = ProxyState.PausedByUser, Stop = new StopFound(true, Taken) }, Taken); }
                string line = w.AHero.Line;
                windows.Answers(opened: false);
                Assert.Equal(line, w.AHero.Line);
            }
            finally { w.Close(); }
        }
    });

    [Theory]
    [MemberData(nameof(Places))]
    public void ALateAnswerChangesNothingInAClosedWindow(string page) => Sta.Run(() =>
    {
        foreach (bool opened in Either)
        {
            SlowWindows windows = new();
            (MainWindow w, _, Button button, _) = Showing(page, windows);
            Click(button);
            (string line, object label) = (w.AHero.Line, w.AAction.Content);
            w.Close();
            windows.Answers(opened);
            Assert.Equal((line, label), (w.AHero.Line, w.AAction.Content));
        }
    });

    /// <summary>Check again leads once Windows Security is open, but not when sharing is no longer blocked by then.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WindowsSecurityThatOpensLateLeadsOnOnlyWhileSharingIsBlocked(bool stillBlocked) => Sta.Run(() =>
    {
        SlowWindows windows = new();
        (MainWindow w, ProxyStatus status, Button button, _) = Showing("security", windows);
        try
        {
            Click(button);
            if (!stillBlocked) { w.Apply(Helping, Taken); }
            windows.Answers(opened: true);
            Assert.Equal(stillBlocked, status.IsProgramBlocked);
            Assert.Equal(stillBlocked ? MainWindow.CheckAgainLabel : "Stop sharing", w.AAction.Content);
        }
        finally { w.Close(); }
    });

    /// <summary>The strip's link and the button of a state this version does not know open the same page.</summary>
    [Fact]
    public void ADownloadPageThatOpensSlowlyIsOpenedOnceFromTheStrip() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.PageOnly);
        using ReleaseNews news = new(update.Update);
        SlowWindows windows = new();
        MainWindow w = new(new ProxyStatus(), news) { Clock = () => Taken };
        w.Pages.Away = windows.Ask;
        try
        {
            w.Apply(Helping, Taken);
            PjUpdates.Settle();
            Click(w.AStrip.Line.First);
            Click(w.AStrip.Line.First);
            Assert.Equal((1, "Version 0.9.1 is out."), (windows.Asked, w.Notice()));
            windows.Answers(opened: false);
            Assert.Equal("The download page did not open.", w.Notice());
            Assert.Equal("Sharing is working.", w.AHero.Line);   // said once, in the strip
        }
        finally { w.Close(); }
    });

    [Fact]
    public void AboutStaysAliveAndSaysALateFailureOnlyWhereNothingNewerIsOnShow() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SlowWindows windows = new();
        AboutWindow w = new(_ => throw new Win32Exception(1155), Path.GetTempPath());
        w.Pages.Away = windows.Ask;
        Click(w.ASource);
        Click(w.ASource);
        Assert.Equal((1, Visibility.Collapsed), (windows.Asked, w.AProblem.Visibility));
        windows.Answers(opened: false);
        Assert.Equal(AboutWindow.DidNotOpenText + "\n" + AboutWindow.SourceOnline, w.AProblem.Text);
        foreach (bool opened in Either)
        {
            Click(w.ASource);
            w.Pages.Away = opens => Task.FromResult(opens());
            Click(w.AAllChanges);   // pressed later, answered first
            string newer = w.AProblem.Text;
            Assert.EndsWith(AboutWindow.ChangesOnline, newer, StringComparison.Ordinal);
            windows.Answers(opened);
            Assert.Equal((newer, Visibility.Visible), (w.AProblem.Text, w.AProblem.Visibility));
            w.Pages.Away = windows.Ask;
        }
        Click(w.ASource);
        string last = w.AProblem.Text;
        w.Close();
        windows.Answers(opened: false);
        Assert.Equal(last, w.AProblem.Text);
    });

    /// <summary>A file that does not open and the page after it are one press, away from the window's thread.</summary>
    [Fact]
    public void AboutTriesTheFileAndItsPageInOneGoOffTheWindowsThread() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = Path.Join(Path.GetTempPath(), "pjpages-" + Guid.NewGuid().ToString("N")[..8]);
        _ = Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Join(dir, "LICENSE"), "x");
            List<(string File, int Thread)> tried = [];
            int asked = 0;
            AboutWindow w = new(i =>
            {
                tried.Add((Path.GetFileName(i.FileName), Environment.CurrentManagedThreadId));
                throw new Win32Exception(2);
            }, dir);
            w.Pages.Away = opens => { asked++; return PageOpener.OnAnotherThread(opens); };
            Click(w.ALicence);
            Assert.True(Sta.Until(() => w.AProblem.IsVisible || w.AProblem.Visibility == Visibility.Visible));
            Assert.Equal((1, 2), (asked, tried.Count));
            Assert.Equal("notepad.exe", tried[0].File, ignoreCase: true);
            Assert.DoesNotContain(tried, t => t.Thread == Environment.CurrentManagedThreadId);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void AFixThatDoesNotOpenIsToldOnceWindowsAnswers() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SlowWindows windows = new();
        List<string> told = [];
        foreach (bool opened in Either)
        {
            Task applied = RefusalFixes.ApplyAsync(RefusalFixes.InstallAgain, _ => true, _ => null,
                said => told.Add(said.Statement), new PageOpener { Away = windows.Ask });
            Assert.False(applied.IsCompleted);
            Assert.Empty(told);
            windows.Answers(opened);
            Assert.True(applied.IsCompletedSuccessfully);
        }
        Assert.Equal([RefusalFixes.PageNotOpened.Statement], told);
    });

    [Fact]
    public void AnInstalledCopyIsHandedOverAtOnceOnTheWindowsThread() => Sta.Run(() =>
    {
        SlowWindows windows = new();
        ElevatedFix copy = new(ElevatedFixKind.OpenInstalledCopy, "PuddleJumper.App.exe");
        int handedOn = 0;
        Task applied = RefusalFixes.ApplyAsync(copy, HandOver, _ => null, said => Assert.Fail(said.Statement), new PageOpener { Away = windows.Ask });
        Assert.Equal((true, Environment.CurrentManagedThreadId, 0), (applied.IsCompletedSuccessfully, handedOn, windows.Asked));

        bool HandOver(string target)
        {
            handedOn = Environment.CurrentManagedThreadId;
            return target == copy.Target;
        }
    });

    /// <summary>The other tests are answered at once (<see cref="TestInit"/>). This is what a person's window does.</summary>
    [Fact]
    public void WithoutAStandInAPageIsOpenedOffTheWindowsThread() => Sta.Run(() =>
    {
        Func<Func<bool>, Task<bool>>? standIn = PageOpener.TestAway;
        PageOpener.TestAway = null;
        try
        {
            int window = Environment.CurrentManagedThreadId;
            Assert.True(new PageOpener().Away(() => Environment.CurrentManagedThreadId != window).GetAwaiter().GetResult());
        }
        finally { PageOpener.TestAway = standIn; }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFixIsToldOverItsWindowUnlessThatIsClosedByThen(bool closed) => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Sta.UseDispatcherContext();
        Window owner = new() { ShowInTaskbar = false };
        Looks.ShowOutOfSight(owner);
        Action<RefusalFixes.FixNotOpened> tell = RefusalFixes.TellOver(owner);
        if (closed) { owner.Close(); }
        int seen = 0;
        DispatcherTimer looks = new(TimeSpan.FromMilliseconds(20), DispatcherPriority.Background, (_, _) =>
        {
            foreach (ConfirmWindow c in PresentationSource.CurrentSources.OfType<HwndSource>()
                .Select(s => s.RootVisual).OfType<ConfirmWindow>().ToList())
            {
                seen++;
                c.Close();
            }
        }, Dispatcher.CurrentDispatcher);
        tell(new("It did not open", "Try again."));
        if (closed) { _ = Sta.Until(() => seen > 0, TimeSpan.FromMilliseconds(300)); } else { Assert.True(Sta.Until(() => seen > 0)); }
        looks.Stop();
        Assert.Equal(closed ? 0 : 1, seen);
        if (!closed) { owner.Close(); }
    });

    [Fact]
    public async Task APageCanBeAskedForAgainAfterAFailureOfAnyKind()
    {
        PageOpener pages = new() { Away = PageOpener.OnAnotherThread };
        _ = await Assert.ThrowsAsync<InvalidDataException>(() => pages.OpenAsync("a", () => throw new InvalidDataException()));
        Assert.True(await pages.OpenAsync("a", () => true));
        TaskCompletionSource<bool> slow = new();
        pages.Away = _ => slow.Task;
        Task<bool?> first = pages.OpenAsync("a", () => true);
        Assert.Null(await pages.OpenAsync("a", () => true));
        Task<bool?> other = pages.OpenAsync("b", () => true);   // another page is not held up
        slow.SetResult(false);
        Assert.Equal((false, false), (await first, await other));
    }
}
