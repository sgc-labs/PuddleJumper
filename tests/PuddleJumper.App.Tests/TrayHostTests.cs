// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PuddleJumper.App;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The tray icon's behaviour, run with no real tray: its menu and how it is rebuilt, the About, Settings and
/// Start-with-Windows choices, the guarded Start and Stop, notifications, asking the proxy only while the window is
/// closed, drawing the icons again when high contrast or the theme changes, and its end.
/// </summary>
public sealed partial class TrayHostTests
{
    private static SnowflakeReading Running(ProxyState state = ProxyState.Running) => new()
    {
        State = state,
        ClientsNow = 2,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
    };

    private static TrayLook DarkLook(int size = 16) => new(false, false, Colors.White, Colors.Black, size);

    private sealed class FakeIcon : ITrayIcon
    {
        public readonly List<string> ToolTips = [];
        public readonly List<System.Drawing.Icon> Icons = [];
        public readonly List<IReadOnlyList<TrayMenuItem>> Menus = [];
        public readonly List<string> Notes = [];
        public Action<TrayCommand>? Choose;
        public bool Shown;
        public bool Disposed;

        public event Action? Clicked;

        public event Action? Missing { add { } remove { } }

        public bool IsThere => true;

        public IReadOnlyList<TrayMenuItem> Menu => Menus[^1];

        public string[] MenuText => [.. Menu.Select(i => i.Text)];

        public void Click() => Clicked?.Invoke();

        public void Show() => Shown = true;

        public void SetToolTip(string text) => ToolTips.Add(text);

        public readonly List<(string Words, SummaryLevel? Level, string Today)> States = [];

        public readonly List<string> Reasons = [];

        public void SetState(string words, SummaryLevel? level, IReadOnlyList<TrayNumber>? today, string title, string reason)
        {
            States.Add((words, level, string.Join(", ", today?.Select(n => n.Label + " " + n.Value) ?? [])));
            Reasons.Add(reason);
        }

        public void SetIcon(System.Drawing.Icon icon) => Icons.Add(icon);

        public void SetMenu(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> choose)
        {
            Menus.Add(items);
            Choose = choose;
        }

        public void Notify(string title, string text)
        {
            Assert.Empty(title);   // Windows puts the app's name at the top itself
            Notes.Add(text);
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class FakeTimer : ITrayTimer
    {
        public bool IsEnabled { get; private set; }

        public bool Disposed;

        public event Action? Tick;

        public void Start() => IsEnabled = true;

        public void Stop() => IsEnabled = false;

        public void Fire() => Tick?.Invoke();

        public void Dispose() => Disposed = true;
    }

    private sealed class Rig : IDisposable
    {
        public bool HasShared = true;
        public readonly ProxyStatus Status;
        public readonly FakeIcon Icon = new();
        public readonly FakeTimer Timer = new();
        public readonly List<CancellationToken> ReadTokens = [];
        public readonly List<ControlAction> Controls = [];
        public readonly List<(SummaryLevel? Level, TrayLook Look)> Made = [];
        public readonly List<System.Drawing.Icon> MadeIcons = [];
        public readonly List<string> Actions = [];
        public Func<CancellationToken, Task<SnowflakeReading?>> Read = _ => Task.FromResult<SnowflakeReading?>(null);
        public Func<ControlAction, CancellationToken, Task<ControlResult>> Control = (_, _) => Task.FromResult(ControlResult.Done);
        public Func<CancellationToken, Task<ControlResult>> Probe = _ => Task.FromResult(ControlResult.NotRunning);   // Windows: the service is there and stopped
        public int Probes;
        public Func<CancellationToken, Task<SharingProgramState>> Program = _ => Task.FromResult(SharingProgramState.UpToDate);
        public int ProgramLooks;
        public Func<TrayLook> Look = () => DarkLook();
        public Func<ControlResult, CancellationToken, Task<ServiceDetails>>? Details;
        public Func<Task<bool>>? IsFolderOpen;
        public Exception? ActionThrows;
        public bool WindowOpen;
        public DateTimeOffset Clock = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);   // what the tray believes the time is: a test moves it to be minutes after the start
        public TrayHost Host = null!;

        public Rig(bool administrator = true) =>
            Status = new ProxyStatus { HasShared = () => HasShared, AccountCanApprove = administrator };

        public Rig Build(Func<CancellationToken, Task<SnowflakeReading?>>? read = null)
        {
            if (read is not null) { Read = read; }
            TrayParts parts = new(
                Icon,
                Timer,
                token => { ReadTokens.Add(token); return Read(token); },
                (action, token) => { Controls.Add(action); return Control(action, token); },
                () => Look(),
                (level, look) =>
                {
                    Made.Add((level, look));
                    System.Drawing.Icon icon = (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
                    MadeIcons.Add(icon);
                    return icon;
                },
                TimeSpan.Zero,
                () => Clock,
                token => { Probes++; return Probe(token); },
                token => { ProgramLooks++; return Program(token); })
            { Details = Details, IsFolderOpen = IsFolderOpen };
            Host = new TrayHost(Status, parts, new TrayActions(
                () => WindowOpen,
                () => Do("open"),
                () => Do("settings"),
                () => Do("about"),
                () => Do("exit"),
                () => Do("put right"),
                () => Do("connections")));
            // A proxy that does not answer is "not running" only once the tray has been up for a while (sharing may still be starting after sign-in): the tests that are
            // about what a missing proxy offers begin there. (A test that gives its own read, or the ones below about the first minutes, does not.)
            if (read is null)
            {
                Clock += ProxyStatus.SignInGrace + TimeSpan.FromSeconds(1);
                _ = Status.Observe(null, Clock);
            }
            return this;
        }

        public void Dispose() => Host.Dispose();

        private void Do(string what)
        {
            if (ActionThrows is not null) { throw ActionThrows; }
            Actions.Add(what);
        }
    }

    [Fact]
    public void ItShowsTheIconAndMenuAndAsksTheProxy()
    {
        using Rig rig = new Rig().Build();
        Assert.True(rig.Icon.Shown);
        Assert.True(rig.Timer.IsEnabled);
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);
        Assert.Equal(["Open Puddle Jumper", "Start sharing", "Settings", "About Puddle Jumper", "Close Puddle Jumper"], rig.Icon.MenuText);
        Assert.Equal([null, SummaryLevel.Problem], rig.Made.Select(m => m.Level));   // no badge while it was checking, then the diamond of the first answer (none)
        Assert.Equal(2, rig.Icon.Icons.Count);
        Assert.Single(rig.ReadTokens);   // it asked the proxy once, at the start
    }

    [Fact]
    public void TheTrayIsCheckingUntilTheFirstReading()
    {
        TaskCompletionSource<SnowflakeReading?> first = new();
        using Rig rig = new Rig().Build(_ => first.Task);   // the proxy has not answered yet
        Assert.Equal("Puddle Jumper - Checking", rig.Icon.ToolTips[^1]);   // not "not running": nothing has been asked yet
        Assert.Equal(["Open Puddle Jumper", "About Puddle Jumper", "Close Puddle Jumper"], rig.Icon.MenuText);   // no Settings yet: nothing is known about whether anything is set up, and the window has no Settings button then either
        Assert.Null(Assert.Single(rig.Made).Level);   // no badge: neither the ring of paused nor the diamond of a problem
        first.SetResult(Running());
        Assert.Equal("Puddle Jumper - Helping 2 people now", rig.Icon.ToolTips[^1]);
        Assert.Contains("Stop sharing", rig.Icon.MenuText);
    }

    [Fact]
    public async Task CheckingLastsThreeMinutesByClockThenNotRunning()
    {
        // Sharing is set to start a short while after Windows does, and the tray can start at sign-in: for the first minutes no answer is "checking", however many times
        // the tray (every 30 seconds) has asked. It is the time since the tray started that counts, not the number of misses.
        DateTimeOffset start = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
        TaskCompletionSource<SnowflakeReading?> first = new();
        using Rig rig = new Rig().Build(_ => first.Task);
        int drawn = rig.Icon.ToolTips.Count;
        first.SetResult(null);
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(null);
        for (int seconds = 30; seconds <= 150; seconds += 30)
        {
            rig.Clock = start.AddSeconds(seconds);
            await rig.Host.AskAsync();
            Assert.Equal("Puddle Jumper - Checking", rig.Icon.ToolTips[^1]);   // five polls with no answer, and still checking
        }
        Assert.Equal(drawn, rig.Icon.ToolTips.Count);                           // and nothing was redrawn
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);
        Assert.DoesNotContain("Settings", rig.Icon.MenuText);                   // nothing is known about it yet
        rig.Clock = start + ProxyStatus.SignInGrace + TimeSpan.FromSeconds(1);
        await rig.Host.AskAsync();                                              // three minutes on, still nothing
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
        Assert.Contains("Settings", rig.Icon.MenuText);
    }

    [Fact]
    public async Task AnAnswerInTheSecondMinuteIsNeverNotRunning()
    {
        using Rig rig = new Rig().Build(_ => Task.FromResult<SnowflakeReading?>(null));
        rig.Clock = rig.Clock.AddSeconds(90);
        await rig.Host.AskAsync();
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(Running());
        rig.Clock = rig.Clock.AddSeconds(30);
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - Helping 2 people now", rig.Icon.ToolTips[^1]);
        Assert.DoesNotContain(rig.Icon.ToolTips, t => t.Contains("Not running", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ALateFirstAnswerIsNeverCalledNotRunning()
    {
        using Rig rig = new Rig().Build(_ => Task.FromResult<SnowflakeReading?>(null));
        Assert.Equal("Puddle Jumper - Checking", rig.Icon.ToolTips[^1]);
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(Running());
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - Helping 2 people now", rig.Icon.ToolTips[^1]);
        Assert.DoesNotContain(rig.Icon.ToolTips, t => t.Contains("Not running", StringComparison.Ordinal));
    }

    // ---- sharing missing from this PC: the tray asks Windows whether it is there, as the window does ----

    [Fact]
    public async Task AMissingServiceIsSaidAtTheFirstAskAndTheWindowOffersStart()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotInstalled) };   // Windows: no such service
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));       // its own read: still in the first minutes
        Assert.Equal(1, rig.Probes);
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.ReadyToStart.Headline, rig.Icon.ToolTips[^1]);
        // no Settings: there is nothing to change yet. No Start: the window says what sharing means, beside its button
        Assert.Equal(["Open Puddle Jumper", "About Puddle Jumper", "Close Puddle Jumper"], rig.Icon.MenuText);
        Assert.Empty(rig.Controls);
    }

    [Fact]
    public async Task AStoppedServiceIsStillCheckingAtFirst()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning) };     // a service set to start a little after Windows does is stopped until then
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        Assert.Equal(1, rig.Probes);
        Assert.Equal("Puddle Jumper - Checking", rig.Icon.ToolTips[^1]);
        rig.Clock = rig.Clock.AddSeconds(30);
        await rig.Host.AskAsync();
        Assert.Equal(1, rig.Probes);                                                     // Windows already said it is there: not asked again
        Assert.Equal("Puddle Jumper - Checking", rig.Icon.ToolTips[^1]);                // the grace is the tray's: a stopped service does not end it
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);
        Assert.False(rig.Status.IsStopped);                                              // and the shared status is not told, so the window's view is its own
    }

    [Fact]
    public async Task AMissingProgramIsSaidAtOnceAndStartSharingPutsItBack()
    {
        // an antivirus took the program; the window, opened from the menu, offers to put it back
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning), Program = _ => Task.FromResult(SharingProgramState.Missing) };
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));   // in the first minutes: no grace, nothing can start by itself
        Assert.Equal(1, rig.ProgramLooks);
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.ProgramMissing.Headline, rig.Icon.ToolTips[^1]);
        Assert.Equal(SummaryLevel.Problem, rig.Made[^1].Level);
        Assert.Equal(["Open Puddle Jumper", "Start sharing", "Settings", "About Puddle Jumper", "Close Puddle Jumper"], rig.Icon.MenuText);   // it puts the program back
        rig.Clock = rig.Clock.AddSeconds(30);
        await rig.Host.AskAsync();
        Assert.Equal(1, rig.ProgramLooks);   // looked at as seldom as Windows is asked
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(Running());   // put back from the window
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - Helping 2 people now", rig.Icon.ToolTips[^1]);
        Assert.False(rig.Status.IsProgramMissing);
    }

    [Fact]
    public async Task AServiceWithoutItsFolderIsPutRightByStartSharing()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning), Program = _ => Task.FromResult(SharingProgramState.NotSetUp) };
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        Assert.Equal(1, rig.ProgramLooks);
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.NeedsPuttingRight.Headline, rig.Icon.ToolTips[^1]);
        Assert.Equal(SummaryLevel.Problem, rig.Made[^1].Level);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
        await rig.Host.RunAsync(TrayCommand.Start);   // a start of what is not there: the menu offers the other
        Assert.Empty(rig.Controls);
        await rig.Host.RunAsync(TrayCommand.PutRight);
        Assert.Equal(["put right"], rig.Actions);
    }

    [Fact]
    public async Task AStartThatFindsNoProgramSaysItIsMissing()
    {
        Rig rig = new() { Control = (_, _) => Task.FromResult(ControlResult.ProgramMissing), Program = _ => Task.FromResult(SharingProgramState.Missing) };
        rig.Probe = _ => Task.FromResult(ControlResult.NotAllowed);   // the tray learns nothing before the press
        using Rig built = rig.Build();
        Assert.Contains("Start sharing", rig.Icon.MenuText);
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.ProgramMissing.Headline, rig.Icon.ToolTips[^1]);
        Assert.Contains("Start sharing", rig.Icon.MenuText);   // the next press puts it back
        Assert.Contains(rig.Icon.Notes, n => n.Contains(SnowflakeServiceControl.Sentence(ControlResult.ProgramMissing), StringComparison.Ordinal));
    }

    [Fact]
    public async Task AStartAnAntivirusStopsSaysItIsBlocked()
    {
        // Windows answered ERROR_VIRUS_INFECTED; Open offers Windows Security in the window
        Rig rig = new() { Control = (_, _) => Task.FromResult(ControlResult.ProgramBlocked) };
        using Rig built = rig.Build();
        Assert.Contains("Start sharing", rig.Icon.MenuText);
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.ProgramBlocked.Headline, rig.Icon.ToolTips[^1]);
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);
        Assert.Contains(rig.Icon.Notes, n => n.Contains(SnowflakeServiceControl.Sentence(ControlResult.ProgramBlocked), StringComparison.Ordinal));
        Assert.True(rig.Status.IsProgramBlocked);
    }

    [Fact]
    public async Task WindowsIsAskedAtMostEveryThirtySeconds()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.Failed) };          // Windows did not answer in time: the only answer that is asked again
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        Assert.Equal(1, rig.Probes);                                                     // the first ask, at the start
        rig.Clock = rig.Clock.AddSeconds(10);
        await rig.Host.AskAsync();
        Assert.Equal(1, rig.Probes);                                                     // ten seconds on: not again
        rig.Clock = rig.Clock.AddSeconds(20);
        await rig.Host.AskAsync();
        Assert.Equal(2, rig.Probes);                                                     // thirty: again
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(Running());
        rig.Clock = rig.Clock.AddSeconds(60);
        await rig.Host.AskAsync();
        Assert.Equal(2, rig.Probes);                                                     // an answer: nothing to ask Windows
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(null);
        rig.Probe = _ => Task.FromResult(ControlResult.NotInstalled);
        rig.Clock = rig.Clock.AddSeconds(60);
        await rig.Host.AskAsync();                                                       // the first miss after a good reading is kept as it was, but Windows is asked
        Assert.Equal(3, rig.Probes);
        rig.Clock = rig.Clock.AddSeconds(60);
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.ReadyToStart.Headline, rig.Icon.ToolTips[^1]);
        rig.Clock = rig.Clock.AddMinutes(10);
        await rig.Host.AskAsync();
        Assert.Equal(3, rig.Probes);                                                     // known not set up: no process every 30 seconds for as long as the tray runs
    }

    [Fact]
    public async Task UpButSilentShowsUnreadableStatusAndIsAskedAgain()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        using Rig built = rig.Build();
        rig.Clock = rig.Clock.AddMinutes(1);
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.OnButSilent.Headline + ". It may still be on", rig.Icon.ToolTips[^1]);
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);
        Assert.Contains("Stop sharing", rig.Icon.MenuText);                              // it may still be sharing: Stop is how to be sure it is not
        Assert.Equal("Close Puddle Jumper", rig.Icon.MenuText[^1]);                      // but that is not known, so Close does not say it stays on
        rig.Probe = _ => Task.FromResult(ControlResult.NotRunning);
        rig.Clock = rig.Clock.AddMinutes(1);
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);
    }

    [Fact]
    public async Task StopWorksOnAServiceWithNoReadableStatus()
    {
        List<ControlAction> ran = [];
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        rig.Control = (action, _) => { ran.Add(action); rig.Probe = _ => Task.FromResult(ControlResult.Paused); return Task.FromResult(ControlResult.Done); };
        using Rig built = rig.Build();
        rig.Clock = rig.Clock.AddMinutes(4);
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.OnButSilent.Headline + ". It may still be on", rig.Icon.ToolTips[^1]);
        await rig.Host.RunAsync(TrayCommand.Stop);
        Assert.Equal([ControlAction.Stop], ran);
        Assert.Equal("Puddle Jumper - Stopped", rig.Icon.ToolTips[^1]);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
    }

    [Fact]
    public async Task AStoppedServiceOffersStartAndIsAskedAgain()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.Paused) };
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        rig.Clock = rig.Clock.AddMinutes(1);
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - Stopped", rig.Icon.ToolTips[^1]);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
        rig.Probe = _ => Task.FromResult(ControlResult.Done);                            // started since, from somewhere else
        rig.Clock = rig.Clock.Add(ProxyStatus.SignInGrace);
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.OnButSilent.Headline + ". It may still be on", rig.Icon.ToolTips[^1]);
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);
    }

    /// <summary>A person's stop is said at once, in the first minutes too: sharing that was stopped does not start by itself, so there is nothing to wait for.</summary>
    [Fact]
    public async Task AStopThatIsWrittenDownIsSaidAtOnceWithStart()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning), Details = (_, _) => Task.FromResult(new ServiceDetails(Stop: new StopFound(true, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)))) };
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        Assert.Equal("Puddle Jumper - Stopped", rig.Icon.ToolTips[^1]);
        Assert.Equal(["Open Puddle Jumper", "Start sharing", "Settings", "About Puddle Jumper", "Close Puddle Jumper"], rig.Icon.MenuText);
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal([ControlAction.Start], rig.Controls);
    }

    /// <summary>
    /// A folder that others can change holds back every account's Start until it is mended.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFolderOthersCanChangeHoldsAStartBack(bool administrator)
    {
        bool open = true;
        using Rig rig = new Rig(administrator) { IsFolderOpen = () => Task.FromResult(open) }.Build();
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Empty(rig.Controls);
        Assert.Equal(ElevatedReasons.OnShow(ElevatedWhy.FolderNotSafe), rig.Icon.Notes[^1]);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
        open = false;
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal([ControlAction.Start], rig.Controls);
    }

    /// <summary>Sharing may begin while the folder is looked at, and then there is nothing left to start.</summary>
    [Fact]
    public async Task AStartThatNoLongerFitsAfterTheLookAtTheFolderIsNotAsked()
    {
        using Rig rig = new();
        rig.IsFolderOpen = () =>
        {
            _ = rig.Status.Show(Running(), rig.Clock);
            return Task.FromResult(false);
        };
        _ = rig.Build();
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Empty(rig.Controls);
    }

    /// <summary>A service Windows put back without its identity cannot start, and will not by itself: the tray says so in the first minutes too, and its Start puts that right.</summary>
    [Fact]
    public async Task AServiceThatCannotShareAsItIsIsPutRightFromTheTray()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning), Details = (_, _) => Task.FromResult(new ServiceDetails(NoIdentity: true)) };
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.DoesNotContain(ControlAction.Start, rig.Controls);   // Windows would refuse a plain one
    }

    /// <summary>Before the first Start the tray offers no Start of its own: what sharing means is said in the window, beside its button.</summary>
    [Fact]
    public void BeforeTheFirstStartTheTrayLeavesStartToTheWindow()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning), Details = (_, _) => Task.FromResult(new ServiceDetails(Stop: new StopFound(true))), HasShared = false };
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        Assert.Equal("Puddle Jumper - Ready to start", rig.Icon.ToolTips[^1]);
        Assert.Equal(["Open Puddle Jumper", "Settings", "About Puddle Jumper", "Close Puddle Jumper"], rig.Icon.MenuText);
    }

    /// <summary>An account that never started sharing is asked about Tor in the window: the tray offers it no Start, and a menu left open from before only opens the window.</summary>
    [Fact]
    public async Task AFirstStartIsNeverMadeFromTheTray()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning), Details = (_, _) => Task.FromResult(new ServiceDetails(Stop: new StopFound(true, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)))), HasShared = false };
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        Assert.Equal("Puddle Jumper - Stopped", rig.Icon.ToolTips[^1]);
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Empty(rig.Controls);
        Assert.Equal(["open"], rig.Actions);
    }

    // ---- sharing that runs without its status page: the tray must come to say what the window says ----

    [Fact]
    public async Task AStopAfterTheWindowSawItUpIsNotRunning()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning) };
        using Rig built = rig.Build();                                                   // the tray learned "there and stopped"
        rig.Status.NoteStopped(false);                                                   // the window, later: up, and silent
        _ = rig.Status.Observe(null, rig.Clock, forWindow: true);
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.OnButSilent.Headline + ". It may still be on", rig.Icon.ToolTips[^1]);
        rig.Clock = rig.Clock.AddMinutes(1);                                             // the window is closed and sharing has stopped
        await rig.Host.AskAsync();
        Assert.Equal(2, rig.Probes);
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
    }

    [Theory]
    [InlineData(true)]                                                                   // pressed in the tray's menu
    [InlineData(false)]                                                                  // pressed in the window, which was then closed
    public async Task AfterAnAcceptedStartItAsksAgainAndSaysOnButSilent(bool fromTheTray)
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning) };
        using Rig built = rig.Build();
        rig.Probe = _ => Task.FromResult(ControlResult.Done);                            // it starts, and another program has the status page's port
        if (fromTheTray) { await rig.Host.RunAsync(TrayCommand.Start); }
        else { rig.Status.NoteStartAccepted(rig.Clock); }
        rig.Clock = rig.Clock.AddMinutes(1);                                             // past the grace after a Start
        await rig.Host.AskAsync();
        rig.Clock = rig.Clock.Add(ProxyStatus.StartPatience);
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.OnButSilent.Headline + ". It may still be on", rig.Icon.ToolTips[^1]);
        Assert.DoesNotContain(rig.Icon.ToolTips, t => t.Contains(SnowflakeSummary.NotStaying.Headline, StringComparison.Ordinal));
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);
    }

    [Fact]
    public async Task AStopInTheFirstMinutesIsCheckedOnceMore()
    {
        Rig rig = new() { Probe = _ => Task.FromResult(ControlResult.NotRunning) };     // set to start a little after Windows does
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        rig.Probe = _ => Task.FromResult(ControlResult.Done);                            // started by Windows since, without its status page
        rig.Clock = rig.Clock.Add(ProxyStatus.SignInGrace + TimeSpan.FromSeconds(1));
        await rig.Host.AskAsync();
        Assert.Equal(2, rig.Probes);
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.OnButSilent.Headline + ". It may still be on", rig.Icon.ToolTips[^1]);
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);
    }

    [Theory]
    [InlineData(ControlResult.NotRunning)]
    [InlineData(ControlResult.NotAllowed)]
    public async Task OnceSharingIsThereNoProbeUntilAReadingComesAndGoes(ControlResult there)
    {
        Rig rig = new() { Probe = _ => Task.FromResult(there) };                         // set up, and stopped (or starting, or not ours to ask about) for good
        using Rig built = rig.Build();                                                    // past the first minutes: "Not running"
        rig.Clock = rig.Clock.AddMinutes(1);
        await rig.Host.AskAsync();                                                       // "stopped" said in the first minutes is asked about once more after them
        int first = rig.Probes;
        Assert.Equal(there == ControlResult.NotRunning ? 2 : 1, first);
        for (int i = 0; i < 20; i++)
        {
            rig.Clock = rig.Clock.AddMinutes(1);
            await rig.Host.AskAsync();
        }
        Assert.Equal(first, rig.Probes);                                                 // twenty minutes of polls: no question to Windows each 30 seconds for as long as the tray runs
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(Running());
        rig.Clock = rig.Clock.AddMinutes(1);
        await rig.Host.AskAsync();                                                       // it came back on
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(null);
        rig.Probe = _ => Task.FromResult(ControlResult.NotInstalled);
        for (int i = 0; i < 3; i++)
        {
            rig.Clock = rig.Clock.AddMinutes(1);
            await rig.Host.AskAsync();
        }
        Assert.Equal(first + 1, rig.Probes);                                             // and went again: is it still there is a new question, asked once
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.ReadyToStart.Headline, rig.Icon.ToolTips[^1]);
    }

    [Fact]
    public void AProbeThatFailsOrIsCancelledLeavesTheTrayAsItWas()
    {
        Rig rig = new() { Probe = _ => throw new InvalidOperationException("sc.exe") };
        using Rig built = rig.Build(_ => Task.FromResult<SnowflakeReading?>(null));
        Assert.Equal("Puddle Jumper - Checking", rig.Icon.ToolTips[^1]);
    }

    // ---- Start sharing from the tray says "Starting up" from the press ----

    [Fact]
    public async Task StartingUpIsShownFromThePress()
    {
        TaskCompletionSource<ControlResult> held = new();
        using Rig rig = new Rig().Build();
        rig.Control = (_, _) => held.Task;
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);
        Task pressed = rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal("Puddle Jumper - Starting up", rig.Icon.ToolTips[^1]);   // while the press waits for its answer, Windows is already starting it
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);            // and Start is not offered twice
        await rig.Host.AskAsync();                                            // a poll meanwhile, with no answer
        Assert.Equal("Puddle Jumper - Starting up", rig.Icon.ToolTips[^1]);
        held.SetResult(ControlResult.Done);
        await pressed;
        Assert.Equal("Puddle Jumper - Starting up", rig.Icon.ToolTips[^1]);
    }

    [Theory]
    [InlineData(ControlResult.Failed)]
    [InlineData(ControlResult.NotAllowed)]
    public async Task ARefusedStartPutsBackWhatWasShown(ControlResult result)
    {
        TaskCompletionSource<ControlResult> held = new();
        using Rig rig = new Rig().Build();
        rig.Control = (_, _) => held.Task;
        Task pressed = rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal("Puddle Jumper - Starting up", rig.Icon.ToolTips[^1]);
        held.SetResult(result);
        await pressed;
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);   // no "Starting up" left for a press that was not taken
        Assert.Contains("Start sharing", rig.Icon.MenuText);
        Assert.Equal(SnowflakeServiceControl.Sentence(result), rig.Icon.Notes[^1]);
    }

    [Fact]
    public async Task AThrowingStartLeavesNoStartingUp()
    {
        using Rig rig = new Rig().Build();
        rig.Control = (_, _) => throw new InvalidOperationException("sc.exe");
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
    }

    [Fact]
    public async Task SwitchedOffSharingIsPutRightThroughTheWindow()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(ProxyState.Off), DateTimeOffset.Now);
        Assert.Equal(["Open Puddle Jumper", "Start sharing", "Connections", "Settings", "About Puddle Jumper", "Close Puddle Jumper"], rig.Icon.MenuText);
        Assert.Equal("Puddle Jumper - Switched off", rig.Icon.ToolTips[^1]);
        await rig.Host.RunAsync(TrayCommand.PutRight);
        Assert.Equal(["put right"], rig.Actions);   // the window asks Windows for permission and shows its progress; the tray never touches the service
        Assert.Empty(rig.Controls);
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        await rig.Host.RunAsync(TrayCommand.PutRight);   // a menu that was open while it came back on: nothing
        Assert.Equal(["put right"], rig.Actions);
    }

    [Fact]
    public void AClickOnTheIconOpensTheWindow()
    {
        using Rig rig = new Rig().Build();
        rig.Icon.Click();
        Assert.Equal(["open"], rig.Actions);
    }

    /// <summary>Close is one entry in every state, and closing never stops sharing: the stop is its own entry.</summary>
    [Fact]
    public async Task CloseClosesOnlyTheAppInEveryState()
    {
        using Rig rig = new Rig().Build();
        foreach (ProxyState state in Enum.GetValues<ProxyState>())
        {
            _ = rig.Status.Observe(Running(state), DateTimeOffset.Now);
            Assert.Single(rig.Icon.MenuText, t => t.Contains("Close", StringComparison.Ordinal));
        }
        await rig.Host.RunAsync(TrayCommand.Exit);
        Assert.Equal(["exit"], rig.Actions);
        Assert.Empty(rig.Controls);
    }

    /// <summary>Sharing that paused by itself, on battery, limited data or at the data limit, can still be stopped, so that it does not come back.</summary>
    [Theory]
    [InlineData(ProxyState.PausedOnBattery)]
    [InlineData(ProxyState.PausedOnMetered)]
    [InlineData(ProxyState.PausedByCap)]
    [InlineData(ProxyState.PausedUntilSaved)]
    public async Task AnAutomaticPauseCanBeStopped(ProxyState state)
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(state), DateTimeOffset.Now);
        Assert.Contains("Stop sharing", rig.Icon.MenuText);
        await rig.Host.RunAsync(TrayCommand.Stop);
        Assert.Equal([ControlAction.Stop], rig.Controls);
    }

    /// <summary>An earlier sharing program forgets the stop at the next restart. Nothing else in the tray says so, and a stop that lasts needs no word.</summary>
    [Theory]
    [InlineData(false, "Stopped until this PC restarts.")]
    [InlineData(true, null)]
    public async Task AStopThatEndsWithARestartIsSaidOnce(bool written, string? said)
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), rig.Clock);
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(Running(ProxyState.PausedByUser) with { Stop = new StopFound(written) });   // the page still answers
        await rig.Host.RunAsync(TrayCommand.Stop);
        await rig.Host.AskAsync();
        Assert.Equal(said is null ? [] : [said], rig.Icon.Notes);
    }

    [Fact]
    public void TooltipIconAndMenuFollowTheProxy()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        Assert.Equal("Puddle Jumper - Helping 2 people now", rig.Icon.ToolTips[^1]);
        Assert.Contains("Stop sharing", rig.Icon.MenuText);
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);
        Assert.Equal(SummaryLevel.Good, rig.Made[^1].Level);
        Assert.Equal("Close Puddle Jumper (sharing stays on)", rig.Icon.MenuText[^1]);   // closing the app leaves the service sharing, so Close says so
        _ = rig.Status.Observe(Running(ProxyState.PausedByUser), DateTimeOffset.Now);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
        Assert.Equal("Close Puddle Jumper", rig.Icon.MenuText[^1]);   // stopped: nothing to say stays on
        Assert.Equal("Puddle Jumper - Stopped", rig.Icon.ToolTips[^1]);   // the ring was drawn while it was checking, and is kept
    }

    /// <summary>Sharing that pauses by itself can still be stopped, so the entries do the same things as before: only what Close says is different.</summary>
    [Fact]
    public void CloseNoLongerSaysSharingStaysOnOnceItPausedByItself()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        IReadOnlyList<TrayMenuItem> sharing = rig.Icon.Menu;
        _ = rig.Status.Observe(Running(ProxyState.PausedOnBattery), DateTimeOffset.Now);
        Assert.Equal(sharing.Select(m => m.Command), rig.Icon.Menu.Select(m => m.Command));
        Assert.Equal(TrayModel.CloseWhileSharing, sharing[^1].Text);
        Assert.Equal(TrayModel.Close, rig.Icon.MenuText[^1]);
    }

    [Fact]
    public void ASecondReadingThatChangesNothingTouchesNothing()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        (int tips, int icons, int menus) = (rig.Icon.ToolTips.Count, rig.Icon.Icons.Count, rig.Icon.Menus.Count);
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now.AddSeconds(5));   // the same sentence, level and button
        Assert.Equal((tips, icons, menus), (rig.Icon.ToolTips.Count, rig.Icon.Icons.Count, rig.Icon.Menus.Count));   // an open menu is never swapped under the person
    }

    [Fact]
    public void EachLevelsIconIsDrawnOnceAndKept()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        _ = rig.Status.Observe(Running(ProxyState.PausedByUser), DateTimeOffset.Now);
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);   // back to working: the first one again
        _ = rig.Status.Observe(Running(ProxyState.PausedByUser), DateTimeOffset.Now);
        Assert.Equal(4, rig.Made.Count);   // no badge while it was checking, the diamond of the first (no answer) ask, working, paused
        Assert.Equal(4, rig.Host.CachedIcons);
        Assert.Same(rig.MadeIcons[2], rig.Icon.Icons[^2]);
    }

    [Theory]
    [InlineData(TrayCommand.Open, "open")]
    [InlineData(TrayCommand.Connections, "connections")]
    [InlineData(TrayCommand.Settings, "settings")]
    [InlineData(TrayCommand.About, "about")]
    [InlineData(TrayCommand.Exit, "exit")]
    public async Task APlainMenuChoiceAsksTheAppToDoIt(TrayCommand command, string what)
    {
        using Rig rig = new Rig().Build();
        await rig.Host.RunAsync(command);
        Assert.Equal([what], rig.Actions);
        Assert.Empty(rig.Controls);
        Assert.Empty(rig.Icon.Notes);
    }

    [Fact]
    public void TheStateAndTodaysNumbersReachTheIconWhenTheyChange()
    {
        using Rig rig = new Rig().Build();
        SnowflakeReading on = Running() with { DayConnections = 5, DayKB = 350 };
        rig.Icon.States.Clear();
        _ = rig.Status.Observe(on, DateTimeOffset.Now);
        _ = rig.Status.Observe(on, DateTimeOffset.Now);   // nothing new: nothing is drawn again
        Assert.Equal([("Helping 2 people now", SummaryLevel.Good, "Connections 7, Data used 350 KB")], rig.Icon.States);
        _ = rig.Status.Observe(on with { DayKB = 700 }, DateTimeOffset.Now);
        Assert.Equal("Connections 7, Data used 700 KB", rig.Icon.States[^1].Today);
        Assert.Equal(string.Empty, rig.Icon.Reasons[^1]);
        _ = rig.Status.Observe(on with { ClientsNow = 0, BrokerOk = false }, DateTimeOffset.Now);
        Assert.Equal("New people cannot connect just now.", rig.Icon.Reasons[^1]);
        Assert.Equal("Puddle Jumper - Server not answering. New people cannot connect just now", rig.Icon.ToolTips[^1]);
        // one of three people leaves: the headline and the figures stay, only the sentence changes
        foreach ((int now, int ended) in new[] { (3, 5), (2, 6) })
        {
            _ = rig.Status.Observe(on with { ClientsNow = now, DayConnections = ended, BrokerOk = false }, DateTimeOffset.Now);
            Assert.Equal($"Helping {now} people now.", rig.Icon.Reasons[^1]);
            Assert.Equal($"Puddle Jumper - No new connections. Helping {now} people now", rig.Icon.ToolTips[^1]);
        }
        Assert.Equal(rig.Icon.States[^2], rig.Icon.States[^1]);
    }

    [Fact]
    public async Task APlainChoiceThatFailsIsSaidNotAnEndOfTheApp()
    {
        using Rig rig = new Rig().Build();
        rig.ActionThrows = new InvalidOperationException("no window");
        await rig.Host.RunAsync(TrayCommand.About);
        Assert.Equal("Puddle Jumper could not do that. Try again in a moment.", Assert.Single(rig.Icon.Notes));
        rig.Icon.Click();
        Assert.Equal(2, rig.Icon.Notes.Count);   // a click on the icon likewise
    }

    [Fact]
    public void ChoosingFromTheRealMenuRunsTheCommand()
    {
        using Rig rig = new Rig().Build();
        rig.Icon.Choose!(TrayCommand.Settings);   // what the tray library calls on a click
        Assert.Equal(["settings"], rig.Actions);
    }

    [Fact]
    public async Task StartAsksOnceAndSaysStartingUp()
    {
        using Rig rig = new Rig().Build();   // no answer: the menu offers Start
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal([ControlAction.Start], rig.Controls);
        Assert.Empty(rig.Icon.Notes);   // done is said by the icon, not a notification
        Assert.Equal("Puddle Jumper - Starting up", rig.Icon.ToolTips[^1]);
        Assert.Equal(2, rig.ReadTokens.Count);   // and the proxy is asked what it did
    }

    [Fact]
    public async Task AStartWithNoServiceSendsThePersonToTheWindow()
    {
        using Rig rig = new Rig().Build();
        rig.Control = (_, _) => Task.FromResult(ControlResult.NotInstalled);
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.NotInstalled), Assert.Single(rig.Icon.Notes));
        Assert.Equal("Puddle Jumper - " + SnowflakeSummary.ReadyToStart.Headline, rig.Icon.ToolTips[^1]);
        Assert.DoesNotContain("Start sharing", rig.Icon.MenuText);   // it begins from the start, in the window
        Assert.DoesNotContain("Settings", rig.Icon.MenuText);   // nothing to change while it is not there
    }

    [Fact]
    public async Task StopAndStartOnlyWhileOffered()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        await rig.Host.RunAsync(TrayCommand.Stop);
        Assert.Equal([ControlAction.Stop], rig.Controls);
        _ = rig.Status.Observe(Running(ProxyState.PausedByUser), DateTimeOffset.Now);
        await rig.Host.RunAsync(TrayCommand.Stop);        // a menu that was open while it changed: nothing, not the wrong thing
        Assert.Equal([ControlAction.Stop], rig.Controls);
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal([ControlAction.Stop, ControlAction.Start], rig.Controls);
    }

    [Fact]
    public async Task APressIsNotRepeatedWhileItWorks()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        TaskCompletionSource<ControlResult> held = new();
        rig.Control = (_, _) => held.Task;
        Task first = rig.Host.RunAsync(TrayCommand.Stop);
        await rig.Host.RunAsync(TrayCommand.Stop);
        await rig.Host.RunAsync(TrayCommand.Stop);
        Assert.Single(rig.Controls);
        held.SetResult(ControlResult.Refused);
        await first;
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Refused, ControlAction.Stop), Assert.Single(rig.Icon.Notes));   // the tray's note names the stop that did not happen
        await rig.Host.RunAsync(TrayCommand.Stop);   // once it is over, a press works again
        Assert.Equal(2, rig.Controls.Count);
    }

    [Fact]
    public async Task AStartTheSharingProgramDoesNotTakeIsSaidByTheTrayToo()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(ProxyState.PausedByUser), DateTimeOffset.Now);
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(Running(ProxyState.PausedByUser));
        rig.Control = (_, _) => Task.FromResult(ControlResult.DidNotStart);
        await rig.Host.RunAsync(TrayCommand.Start);
        Assert.Equal("Sharing did not start.", Assert.Single(rig.Icon.Notes));
        Assert.Equal(SnowflakeSummary.DidNotStart.Headline, rig.Status.Current!.Summary.Headline);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // cancelled from inside, not because Puddle Jumper is closing
    public async Task AThrowingPressIsNotedAsNotTakenAndCanBeRetried(bool cancelled)
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        rig.Control = (_, _) => throw (cancelled ? (Exception)new OperationCanceledException() : new InvalidOperationException("boom"));
        await rig.Host.RunAsync(TrayCommand.Stop);
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), Assert.Single(rig.Icon.Notes));
        rig.Control = (_, _) => Task.FromResult(ControlResult.Done);
        await rig.Host.RunAsync(TrayCommand.Stop);
        Assert.Equal(2, rig.Controls.Count);
    }

    [Fact]
    public async Task APressWhileTheAppIsClosingEndsQuietly()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        rig.Control = async (_, closing) => { await Task.Delay(Timeout.InfiniteTimeSpan, closing); return ControlResult.Done; };
        Task pressed = rig.Host.RunAsync(TrayCommand.Stop);
        Assert.False(pressed.IsCompleted);
        rig.Host.Dispose();
        await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Empty(rig.Icon.Notes);
    }

    [Fact]
    public void PollsEveryThirtySecondsWhileWindowIsClosed()
    {
        using Rig rig = new Rig().Build();
        Assert.Equal(TimeSpan.FromSeconds(30), TrayParts.PollEvery);
        int asked = rig.ReadTokens.Count;
        rig.WindowOpen = true;
        rig.Timer.Fire();
        rig.Timer.Fire();
        Assert.Equal(asked, rig.ReadTokens.Count);   // the window's own, faster, asking feeds the same status
        rig.WindowOpen = false;
        rig.Timer.Fire();
        Assert.Equal(asked + 1, rig.ReadTokens.Count);
    }

    [Fact]
    public async Task AnAskThatIsStillUnderWayIsNotAskedAgain()
    {
        TaskCompletionSource<SnowflakeReading?> held = new();
        using Rig rig = new Rig().Build(_ => held.Task);
        Assert.Single(rig.ReadTokens);   // the one at the start, not answered yet
        rig.Timer.Fire();
        rig.Timer.Fire();
        Assert.Single(rig.ReadTokens);
        held.SetResult(Running());
        await rig.Host.AskAsync();   // the answer has been drawn; a new ask goes ahead
        Assert.Equal(2, rig.ReadTokens.Count);
        Assert.Contains("Puddle Jumper - Helping 2 people now", rig.Icon.ToolTips[^1], StringComparison.Ordinal);
    }

    /// <summary>An ask from before a press may answer with what was true before it: the press waits for it and asks again.</summary>
    [Fact]
    public async Task APressLooksAgainOnceAnEarlierLookIsDone()
    {
        using Rig rig = new Rig().Build(_ => Task.FromResult<SnowflakeReading?>(Running()));
        TaskCompletionSource<SnowflakeReading?> earlier = new();
        rig.Read = _ => earlier.Task;
        rig.Timer.Fire();
        Assert.Equal(2, rig.ReadTokens.Count);
        rig.Read = _ => Task.FromResult<SnowflakeReading?>(Running(ProxyState.PausedByUser));
        Task press = rig.Host.RunAsync(TrayCommand.Stop);
        Assert.False(press.IsCompleted);
        earlier.SetResult(Running());
        await press;
        Assert.Equal(3, rig.ReadTokens.Count);
        Assert.Contains("Stopped", rig.Icon.ToolTips[^1], StringComparison.Ordinal);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
    }

    [Fact]
    public async Task APressWaitingForAnEarlierLookEndsQuietlyWhenTheAppCloses()
    {
        Rig rig = new Rig().Build(_ => Task.FromResult<SnowflakeReading?>(Running()));
        rig.Read = _ => new TaskCompletionSource<SnowflakeReading?>().Task;
        rig.Timer.Fire();
        Task press = rig.Host.RunAsync(TrayCommand.Stop);
        Assert.False(press.IsCompleted);
        rig.Dispose();
        await press.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Empty(rig.Icon.Notes);
        Assert.Equal(2, rig.ReadTokens.Count);
    }

    [Fact]
    public async Task AnAskThatFailsInSomeUnexpectedWayIsJustNoReading()
    {
        using Rig rig = new Rig().Build();
        rig.Read = _ => throw new InvalidOperationException("odd");
        await rig.Host.AskAsync();
        Assert.Equal("Puddle Jumper - Not running", rig.Icon.ToolTips[^1]);
        rig.Read = _ => Task.FromCanceled<SnowflakeReading?>(new CancellationToken(true));
        await rig.Host.AskAsync();   // cancelled: nothing drawn, nothing thrown
    }

    [Fact]
    public async Task AFailureDrawingTheIconDoesNotEndTheApp()
    {
        Rig rig = new();
        TrayParts parts = new(rig.Icon, rig.Timer, _ => Task.FromResult<SnowflakeReading?>(null), (_, _) => Task.FromResult(ControlResult.Done), () => DarkLook(),
            (_, _) => throw new InvalidOperationException("no icon"), TimeSpan.Zero);
        using TrayHost host = new(rig.Status, parts, new TrayActions(() => false, () => { }, () => { }, () => { }, () => { }));
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        await host.AskAsync();
        Assert.True(rig.Icon.Shown);
        Assert.Contains("Stop sharing", rig.Icon.MenuText);   // the menu still follows what is offered
        _ = rig.Status.Observe(Running(ProxyState.PausedByUser), DateTimeOffset.Now);
        Assert.Contains("Start sharing", rig.Icon.MenuText);
        Assert.Equal("Puddle Jumper - Stopped", rig.Icon.ToolTips[^1]);
    }

    [Fact]
    public void SayingSomethingIsANotificationAndNothingIsNothing()
    {
        using Rig rig = new Rig().Build();
        rig.Host.Say(string.Empty);
        Assert.Empty(rig.Icon.Notes);
        rig.Host.Say("Hello");
        Assert.Equal(["Hello"], rig.Icon.Notes);
    }

    [Fact]
    public void HighContrastRedrawsTheIcons()
    {
        using Rig rig = new Rig().Build();
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        System.Drawing.Icon[] before = [.. rig.MadeIcons];
        int drawn = rig.Made.Count;
        rig.Host.RefreshLook();   // nothing changed: nothing drawn
        Assert.Equal(drawn, rig.Made.Count);
        TrayLook contrast = DarkLook() with { HighContrast = true };
        rig.Look = () => contrast;
        rig.Host.RefreshLook();
        Assert.Equal((SummaryLevel.Good, contrast), rig.Made[^1]);   // the current level, now, in the new look
        Assert.Same(rig.MadeIcons[^1], rig.Icon.Icons[^1]);
        Assert.Equal(1, rig.Host.CachedIcons);   // the cache was cleared: the others are drawn when they are needed
        Assert.All(before, icon => Assert.Throws<ObjectDisposedException>(() => _ = icon.Handle));   // the old ones are let go, after the tray has the new one
        rig.Host.RefreshLook();
        Assert.Equal(drawn + 1, rig.Made.Count);
    }

    [Theory]
    [InlineData(true, false, 16)]    // the taskbar's theme switched to light
    [InlineData(false, false, 24)]   // the scaling changed to 150%
    public void ThemeOrScalingChangeRedrawsTheIcons(bool light, bool contrast, int size)
    {
        using Rig rig = new Rig().Build();
        TrayLook changed = new(light, contrast, Colors.White, Colors.Black, size);
        rig.Look = () => changed;
        rig.Host.RefreshLook();
        Assert.Equal(changed, rig.Made[^1].Look);
        // later levels are drawn in the new look too
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        Assert.Equal(changed, rig.Made[^1].Look);
        Assert.Equal(SummaryLevel.Good, rig.Made[^1].Level);
    }

    [Fact]
    public void ALookThatCannotBeReadLeavesTheIconsAsTheyAre()
    {
        using Rig rig = new Rig().Build();
        int drawn = rig.Made.Count;
        rig.Look = () => throw new UnauthorizedAccessException();
        rig.Host.RefreshLook();
        Assert.Equal(drawn, rig.Made.Count);
        Assert.Equal(2, rig.Host.CachedIcons);   // the one with no badge it showed while checking, and the diamond of the first answer (none)
    }

    [Fact]
    public async Task AfterDisposeNothingRunsAndEverythingIsLetGo()
    {
        TaskCompletionSource<SnowflakeReading?> held = new();
        Rig rig = new Rig().Build(_ => held.Task);
        CancellationToken token = rig.ReadTokens[0];
        System.Drawing.Icon[] made = [.. rig.MadeIcons];
        int tips = rig.Icon.ToolTips.Count;
        rig.Host.Dispose();
        Assert.True(rig.Icon.Disposed);
        Assert.False(rig.Timer.IsEnabled);
        Assert.True(rig.Timer.Disposed);
        Assert.True(token.IsCancellationRequested);   // an ask under way is stopped
        Assert.Equal(0, rig.Host.CachedIcons);
        Assert.All(made, icon => Assert.Throws<ObjectDisposedException>(() => _ = icon.Handle));
        held.SetResult(Running());
        _ = rig.Status.Observe(Running(), DateTimeOffset.Now);
        rig.Timer.Fire();
        rig.Icon.Click();
        rig.Host.Say("late");
        rig.Host.RefreshLook();
        await rig.Host.RunAsync(TrayCommand.Open);
        await rig.Host.AskAsync();
        Assert.Equal(tips, rig.Icon.ToolTips.Count);   // the shared status no longer draws it
        Assert.Empty(rig.Icon.Notes);
        Assert.Empty(rig.Actions);
        Assert.Single(rig.ReadTokens);
        rig.Host.Dispose();   // twice is harmless
    }

    [Fact]
    public async Task AnAnswerThatArrivesAfterDisposeIsNotDrawn()
    {
        TaskCompletionSource<SnowflakeReading?> held = new();
        Rig rig = new Rig().Build(_ => held.Task);
        rig.Host.Dispose();
        int tips = rig.Icon.ToolTips.Count;
        held.SetResult(Running());
        await Task.Delay(30);
        Assert.Equal(tips, rig.Icon.ToolTips.Count);
        Assert.Null(rig.Status.Current!.Reading);   // not even observed
    }
}
