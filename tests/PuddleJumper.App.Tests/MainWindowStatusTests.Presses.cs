// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>What the window says after every answer to Start sharing and Stop sharing, and after a fault in the middle of one.</summary>
public sealed partial class MainWindowStatusTests
{
    [Fact]
    public void EveryPressInTheWindowEndsAsListed() => Sta.Run(() => PressCase.AssertAsListed("Presses.window.txt", PressInTheWindow));

    private static List<string> PressInTheWindow(PressCase one)
    {
        Sta.UseDispatcherContext();
        List<string> lines = [];
        DateTimeOffset now = PressCase.Began;
        bool pressed = false;
        PjWindow w = null!;
        w = new(new ProxyStatus { HasShared = () => true })
        {
            Clock = () => now,
            Settle = TimeSpan.Zero,
            Read = _ =>
            {
                if (pressed && lines.Count == 1) { lines.Add("at once: " + Shown(w)); }
                return Task.FromResult(one.Reading(pressed));
            },
            Probe = _ => Task.FromResult(one.Service(pressed)),
            Details = (_, _) => Task.FromResult(one.Details(pressed)),
            ReadSharingProgram = _ => Task.FromResult(pressed ? one.Program : SharingProgramState.UpToDate),
            RunAction = (_, _) => { pressed = true; return Task.FromResult(one.Result); },
        };
        Poll(w);
        if (!one.Early)
        {
            now += ProxyStatus.SignInGrace + TimeSpan.FromSeconds(1);
            Poll(w);
        }
        lines.Add("before: " + Shown(w));
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        lines.Add("after the look: " + Shown(w));
        Poll(w);
        lines.Add("a look later: " + Shown(w));
        w.Close();
        return lines;
    }

    private static string Shown(PjWindow w)
    {
        IEnumerable<Button> shown = new[] { w.AAction, w.ASecond }.Where(b => b.Visibility == Visibility.Visible);
        string buttons = string.Join(", ", shown.Select(b => b.Content));
        return $"{w.AHero.Headline} | {w.AHero.Line} | {(buttons.Length == 0 ? "no button" : buttons)}";
    }

    /// <summary>Nothing there can start by itself, so the first minutes' "Checking" has nothing to wait for; as in the tray.</summary>
    [Theory]
    [InlineData(SharingProgramState.NeedsRepair)]
    [InlineData(SharingProgramState.NotSetUp)]
    public void AStartThatFindsNoProgramSaysNotRunningAtOnce(SharingProgramState found) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        DateTimeOffset now = Taken;
        bool pressed = false;
        ProxyStatus status = new() { HasShared = () => true };
        PjWindow w = new(status)
        {
            Clock = () => now,
            Settle = TimeSpan.FromHours(1),   // no look after the press
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(ControlResult.Failed),   // what Windows says of the service is not known
            ReadSharingProgram = _ => Task.FromResult(pressed ? found : SharingProgramState.UpToDate),
            RunAction = (_, _) => { pressed = true; return Task.FromResult(ControlResult.ProgramMissing); },
        };
        Poll(w);
        now += ProxyStatus.WindowPatience + TimeSpan.FromSeconds(1);
        Poll(w);
        Assert.Equal("Sharing is not ready yet", w.AHero.Headline);
        Click(w.AAction);
        Assert.True(Sta.Until(() => w.AHero.Line.Contains("missing", StringComparison.Ordinal)));
        Assert.True(status.IsStopped);
        Assert.Equal("Not running", w.AHero.Headline);
        w.Close();
    });

    /// <summary>Windows' answer counts without its details, and none from an older look stay beside it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DetailsThatCannotBeReadLeaveWindowsAnswerAlone(bool readBefore) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        DateTimeOffset now = Taken;
        bool readable = readBefore;
        PjWindow w = new(new ProxyStatus { HasShared = () => true })
        {
            Clock = () => now,
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(ControlResult.NotRunning),
            Details = (_, _) => readable
                ? Task.FromResult(new ServiceDetails(Stop: new StopFound(true, Taken)))
                : throw new InvalidOperationException("planted"),
        };
        Poll(w);
        if (readBefore) { Assert.Equal("Stopped", w.AHero.Headline); }
        readable = false;
        now += TimeSpan.FromMinutes(1);
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.DoesNotContain("It stays off", w.AHero.Line, StringComparison.Ordinal);
        Assert.Equal("Start sharing", w.AAction.Content);
        w.Close();
    });

    /// <summary>A start that throws inside the elevated run has no answer: what the look after it finds stays on show.</summary>
    [Fact]
    public void AStartThatThrowsInsideTheRunDoesNotHideWhatTheLookFinds() => Sta.Run(() =>
    {
        bool shares = false;
        PjWindow w = ToPutRight(() => SharingProgramState.NeedsRepair, async (start, cancel) =>
        {
            try { _ = await start(cancel); }
            catch (InvalidOperationException) { shares = true; }
            return Failed("It did not finish.", undone: false);
        });
        w.Read = _ => Task.FromResult(shares ? Reading() : null);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.True(shares);
        Assert.Equal("Stop sharing", w.AAction.Content);
        w.Close();
    });

    /// <summary>No "Starting up" is left behind by a press that Windows did not take: the tray draws from the same status.</summary>
    [Theory]
    [InlineData(PressFault.TheRequestThrows)]
    [InlineData(PressFault.TheLookThrows)]
    [InlineData(PressFault.ClosedDuringTheRequest)]
    [InlineData(PressFault.ClosedDuringTheWait)]
    public void AFaultInAStartInTheWindowTakesStartingUpBack(PressFault fault) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ProxyStatus status = new() { HasShared = () => true };
        bool pressed = false;
        PjWindow w = null!;
        w = new(status)
        {
            Clock = () => Taken,
            Settle = fault == PressFault.ClosedDuringTheWait ? TimeSpan.FromHours(1) : TimeSpan.Zero,
            Read = _ => LookAs<SnowflakeReading?>(null),
            Probe = _ => LookAs(ControlResult.NotRunning),
            RunAction = async (_, cancel) =>
            {
                pressed = true;
                Assert.Equal("Starting up", status.Current!.Summary.Headline);
                if (fault == PressFault.TheRequestThrows) { throw new InvalidOperationException("planted"); }
                if (fault == PressFault.ClosedDuringTheRequest) { await Task.Delay(Timeout.Infinite, cancel); }
                return ControlResult.Failed;
            },
        };
        Poll(w);
        Click(w.AAction);
        Assert.True(Sta.Until(() => pressed));
        if (fault is PressFault.ClosedDuringTheRequest or PressFault.ClosedDuringTheWait) { w.Close(); }
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.NotEqual("Starting up", status.Current!.Summary.Headline);
        Assert.Equal(ControlAction.Start, status.Current.Action);
        w.Close();

        Task<T> LookAs<T>(T found) =>
            pressed && fault == PressFault.TheLookThrows ? throw new InvalidOperationException("planted") : Task.FromResult(found);
    });
}

/// <summary>What goes wrong in the middle of a press.</summary>
public enum PressFault
{
    TheRequestThrows,
    TheLookThrows,
    ClosedDuringTheRequest,
    ClosedDuringTheWait,
}
