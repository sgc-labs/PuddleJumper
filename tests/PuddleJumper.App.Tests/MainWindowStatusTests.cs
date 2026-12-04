// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the main window says about sharing between a press and its answer: "Starting up" from the Start press (#288), the real reason a run of the helper did not
/// finish kept after the progress window is closed (#259), the tray's Switch sharing on reaching the helper (#236), and a newer sharing program said on the main
/// window with its button, and in Settings away from the Remove buttons (#289).
/// </summary>
public sealed class MainWindowStatusTests
{
    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 9, 5, 7, TimeSpan.Zero);

    private static SnowflakeReading Reading(ProxyState state = ProxyState.Running) => new()
    {
        State = state,
        ClientsNow = 3,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
    };

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static void Poll(PjWindow w)
    {
        Task poll = w.PollAsync();
        Assert.True(Sta.Until(() => poll.IsCompleted));
        poll.GetAwaiter().GetResult();
    }

    private static void Wait(Task task)
    {
        Assert.True(Sta.Until(() => task.IsCompleted));
        task.GetAwaiter().GetResult();
    }

    private static int Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    // ---- #288: "Starting up" from the press, not two seconds after it ----

    /// <summary>A window that polls with answers of its own (no reading, and Windows saying the service is there and stopped), on a clock of its own.</summary>
    private static (PjWindow Window, Action<TimeSpan> Pass) Stopped(Func<ControlAction, CancellationToken, Task<ControlResult>> run)
    {
        Sta.UseDispatcherContext();
        DateTimeOffset now = Taken;
        var w = new PjWindow
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(ControlResult.NotRunning),
            Clock = () => now,
            Settle = TimeSpan.Zero,
            RunAction = run,
        };
        return (w, by => now += by);
    }

    [Fact]
    public void StartSharingSaysStartingUpFromThePressWhileWindowsIsStillTakingIt() => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();   // sc.exe has not answered yet
        (PjWindow w, Action<TimeSpan> pass) = Stopped((_, _) => held.Task);
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Click(w.AAction);
        Assert.Equal("Starting up", w.AHero.Headline);              // at once: not "Not running" while Windows is starting the service
        Assert.Equal(Visibility.Collapsed, w.AAction.Visibility);   // and nothing to press twice
        pass(TimeSpan.FromSeconds(5));
        Poll(w);                                                    // a poll meanwhile, and Windows asked again: still "stopped", as it read before it took the press
        Assert.Equal("Starting up", w.AHero.Headline);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Starting up", w.AHero.Headline);
        w.Close();
    });

    [Theory]
    [InlineData(ControlResult.Failed)]
    [InlineData(ControlResult.NotAllowed)]
    [InlineData(ControlResult.Refused)]
    public void AStartThatWindowsDoesNotTakePutsBackWhatWasShownAndSaysWhy(ControlResult result) => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();
        (PjWindow w, _) = Stopped((_, _) => held.Task);
        Poll(w);
        Click(w.AAction);
        Assert.Equal("Starting up", w.AHero.Headline);
        held.SetResult(result);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not running", w.AHero.Headline);              // no "Starting up" left behind for a press that was not taken
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal(SnowflakeServiceControl.Sentence(result), w.AHero.Line);   // and what the press came to stays on the line
        w.Close();
    });

    [Fact]
    public void AStartThatThrowsLeavesNoStartingUpBehind() => Sta.Run(() =>
    {
        (PjWindow w, _) = Stopped((_, _) => throw new InvalidOperationException("sc.exe"));
        Poll(w);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void TheTraySharesTheStartingUpOfAPressInTheWindow() => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();
        ProxyStatus status = new();
        List<string> seen = [];
        status.Changed += v => seen.Add(v.Summary.Headline);
        Sta.UseDispatcherContext();
        var w = new PjWindow(status) { RunAction = (_, _) => held.Task, Settle = TimeSpan.Zero, Probe = _ => Task.FromResult(ControlResult.Done), Read = _ => Task.FromResult<SnowflakeReading?>(null) };
        w.ApplyView(status.Show(null, Taken));
        Click(w.AAction);
        Assert.Equal("Starting up", seen[^1]);                       // what the tray draws from
        Assert.Equal(ControlAction.None, status.Current!.Action);   // so the tray's Start is turned away meanwhile
        held.SetResult(ControlResult.Failed);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(ControlAction.Start, status.Current!.Action);  // and given back when the press was not taken
        w.Close();
    });
}
