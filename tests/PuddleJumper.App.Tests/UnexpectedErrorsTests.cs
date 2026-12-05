// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using Sgc.TestSupport;
using PuddleJumper.App;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The last-resort guard (issue sgc-labs/Chappaai#207): an error nobody expected in a timer's callback or an async poll is caught, counted and said
/// once an hour in plain words, the dispatcher carries on, and the error's own text reaches nothing. Run on real dispatcher threads
/// and with no real tray; the guard is installed only by the running app, so these tests build their own.
/// </summary>
public sealed class UnexpectedErrorsTests
{
    private const string Secret = "a-private-folder-name secret-place";

    private sealed class Clock
    {
        public DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    }

    // --- the once-an-hour limit, pure ---

    [Fact]
    public void TheFirstNoticeIsAllowedAndTheNextWithinTheHourIsNot()
    {
        Clock clock = new();
        NoticeLimit limit = new(TimeSpan.FromHours(1), () => clock.Now);
        Assert.True(limit.TryTake());
        Assert.False(limit.TryTake());
        clock.Now += TimeSpan.FromMinutes(59);
        Assert.False(limit.TryTake());
    }

    [Fact]
    public void ANoticeIsAllowedAgainAfterTheHourAndTheHourStartsFromThatNotice()
    {
        Clock clock = new();
        NoticeLimit limit = new(TimeSpan.FromHours(1), () => clock.Now);
        Assert.True(limit.TryTake());
        clock.Now += TimeSpan.FromHours(1);   // exactly the hour
        Assert.True(limit.TryTake());
        clock.Now += TimeSpan.FromMinutes(30);
        Assert.False(limit.TryTake());   // counted from the second notice, not the first
        clock.Now += TimeSpan.FromMinutes(30);
        Assert.True(limit.TryTake());
    }

    [Fact]
    public void AClockPutBackDoesNotSilenceTheNextNotice()
    {
        Clock clock = new();
        NoticeLimit limit = new(TimeSpan.FromHours(1), () => clock.Now);
        Assert.True(limit.TryTake());
        clock.Now -= TimeSpan.FromDays(1);
        Assert.True(limit.TryTake());
        Assert.False(limit.TryTake());
    }

    // --- the guard ---

    [Fact]
    public void TheNoticeIsInPlainWordsAndNamesAboutsSupportReport()
    {
        Assert.Equal("Puddle Jumper hit a problem and carried on. If this keeps happening, close it from the tray menu and open it again.", UnexpectedErrors.Notice);
        Assert.Contains("Save a record for troubleshooting", File.ReadAllText(Repo.File("src/PuddleJumper.App/AboutWindow.xaml")), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ANoteIsCountedPerSourceAndSaidOnceInTheHour()
    {
        Clock clock = new();
        List<string> said = [];
        using UnexpectedErrors guard = new(said.Add, new NoticeLimit(UnexpectedErrors.NoticeEvery, () => clock.Now));
        guard.Note(ErrorSource.Window);
        guard.Note(ErrorSource.Task);
        guard.Note(ErrorSource.Window);
        Assert.Equal(3, guard.Count);
        Assert.Equal(2, guard.CountOf(ErrorSource.Window));
        Assert.Equal(1, guard.CountOf(ErrorSource.Task));
        Assert.Equal([UnexpectedErrors.Notice], said);
        clock.Now += TimeSpan.FromHours(1);
        guard.Note(ErrorSource.Task);
        Assert.Equal([UnexpectedErrors.Notice, UnexpectedErrors.Notice], said);
    }

    [Fact]
    public void ANoticeThatCannotBeShownIsNotASecondError()
    {
        using UnexpectedErrors guard = new(_ => throw new InvalidOperationException(Secret), new NoticeLimit(UnexpectedErrors.NoticeEvery, () => DateTimeOffset.UtcNow));
        guard.Note(ErrorSource.Window);   // must not throw
        Assert.Equal(1, guard.Count);
    }

    [Fact]
    public void AThrownErrorInADispatcherCallbackIsCaughtCountedAndRateLimitedAndTheDispatcherCarriesOn() => Sta.Run(() =>
    {
        Clock clock = new();
        List<string> said = [];
        using UnexpectedErrors guard = new(said.Add, new NoticeLimit(UnexpectedErrors.NoticeEvery, () => clock.Now));
        guard.WatchWindow(Dispatcher.CurrentDispatcher);

        Dispatcher.CurrentDispatcher.BeginInvoke(() => throw new InvalidOperationException(Secret));
        Assert.True(Sta.Until(() => guard.Count == 1));
        Assert.Equal([UnexpectedErrors.Notice], said);

        Dispatcher.CurrentDispatcher.BeginInvoke(() => throw new InvalidOperationException(Secret));   // the same hour: counted, not said again
        Assert.True(Sta.Until(() => guard.Count == 2));
        Assert.Single(said);
        Assert.Equal(2, guard.CountOf(ErrorSource.Window));

        bool stillRunning = false;   // the dispatcher was not ended by either error
        Dispatcher.CurrentDispatcher.BeginInvoke(() => stillRunning = true);
        Assert.True(Sta.Until(() => stillRunning));

        clock.Now += TimeSpan.FromHours(1);
        Dispatcher.CurrentDispatcher.BeginInvoke(() => throw new InvalidOperationException(Secret));
        Assert.True(Sta.Until(() => guard.Count == 3));
        Assert.Equal(2, said.Count);
        Assert.All(said, s => Assert.DoesNotContain("secret", s, StringComparison.OrdinalIgnoreCase));
    });

    [Fact]
    public void AnAsyncPollThatThrowsOnATimerTickIsCaughtAndTheTimerKeepsTicking() => Sta.Run(() =>
    {
        // The shape of MainWindow's poll: an async lambda on a DispatcherTimer's Tick, whose awaited work fails after a pause.
        Sta.UseDispatcherContext();
        List<string> said = [];
        using UnexpectedErrors guard = new(said.Add, new NoticeLimit(UnexpectedErrors.NoticeEvery, () => DateTimeOffset.UtcNow));
        guard.WatchWindow(Dispatcher.CurrentDispatcher);
        int ticks = 0;
        DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
        timer.Tick += async (_, _) =>
        {
            ticks++;
            await Task.Delay(1);
            throw new InvalidOperationException(Secret);
        };
        timer.Start();
        bool caught = Sta.Until(() => guard.CountOf(ErrorSource.Window) >= 2);   // a second tick after the first one's error: it did not end
        timer.Stop();
        Assert.True(caught);
        Assert.True(ticks >= 2);
        Assert.Single(said);
        Assert.Equal(UnexpectedErrors.Notice, said[0]);
    });

    [Fact]
    public void AForgottenTaskThatFailsIsObservedCountedAndSaid()
    {
        List<string> said = [];
        using UnexpectedErrors guard = new(said.Add, new NoticeLimit(UnexpectedErrors.NoticeEvery, () => DateTimeOffset.UtcNow));
        guard.WatchTasks();
        StartForgottenFailingTask();
        // Another test's forgotten task may also be seen while this one waits, so the count is "at least"; the hour limit still holds.
        bool seen = false;
        for (int i = 0; i < 100 && !seen; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            seen = guard.CountOf(ErrorSource.Task) >= 1;
            if (!seen) { Thread.Sleep(20); }
        }
        Assert.True(seen);
        Assert.Single(said);
        Assert.Equal(UnexpectedErrors.Notice, said[0]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void StartForgottenFailingTask()
    {
        Task task = Task.Run(() => throw new InvalidOperationException(Secret));
        while (!task.IsFaulted) { Thread.Sleep(5); }
    }

    [Fact]
    public void AGuardThatIsDisposedNoLongerCatchesOrSays() => Sta.Run(() =>
    {
        List<string> said = [];
        UnexpectedErrors guard = new(said.Add, new NoticeLimit(UnexpectedErrors.NoticeEvery, () => DateTimeOffset.UtcNow));
        guard.WatchWindow(Dispatcher.CurrentDispatcher);
        guard.Dispose();
        // With nothing watching, an error on the dispatcher is its own (the test's own handler stands in for "the app ends").
        Exception? reached = null;
        Dispatcher.CurrentDispatcher.UnhandledException += (_, e) => { reached = e.Exception; e.Handled = true; };
        Dispatcher.CurrentDispatcher.BeginInvoke(() => throw new InvalidOperationException(Secret));
        Assert.True(Sta.Until(() => reached is not null));
        Assert.Equal(0, guard.Count);
        Assert.Empty(said);
    });

    [Fact]
    public void OnlyTheRunningAppInstallsTheGuardAndTakesItOffOnExit()
    {
        string app = File.ReadAllText(Repo.File("src/PuddleJumper.App/App.xaml.cs"));
        Assert.Contains("UnexpectedErrors.Install(", app, StringComparison.Ordinal);
        Assert.Contains("_errors?.Dispose()", app, StringComparison.Ordinal);
        // No other code in the app hooks the last-resort events, and nothing reads the error's text into the notice.
        string guardFile = Repo.File("src/PuddleJumper.App/UnexpectedErrors.cs");
        foreach (string file in Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.cs", SearchOption.AllDirectories))
        {
            if (file == guardFile || file.Contains(@"\obj\", StringComparison.Ordinal) || file.Contains(@"\bin\", StringComparison.Ordinal)) { continue; }
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("UnhandledException +=", text, StringComparison.Ordinal);
            Assert.DoesNotContain("UnobservedTaskException +=", text, StringComparison.Ordinal);
        }
        string guard = File.ReadAllText(guardFile);
        Assert.DoesNotContain("e.Exception.Message", guard, StringComparison.Ordinal);
        Assert.DoesNotContain("e.Exception.ToString", guard, StringComparison.Ordinal);
        Assert.DoesNotContain("StackTrace", guard, StringComparison.Ordinal);
    }
}
