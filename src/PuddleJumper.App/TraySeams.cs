// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>The tray icon as <see cref="TrayHost"/> uses it, so the host can be tested without a real tray.</summary>
internal interface ITrayIcon : IDisposable
{
    event Action? Clicked;

    /// <summary>Raised when the icon has been missing for some time (<see cref="TrayIconKeeper.Missing"/>).</summary>
    event Action? Missing;

    bool IsThere { get; }

    /// <summary>Keeps trying while Windows does not take the icon.</summary>
    void Show();

    void SetToolTip(string text);

    /// <summary>For the menu's first line and the card that shows while the pointer rests on the icon.</summary>
    /// <param name="words">The state in the main window's words.</param>
    /// <param name="level">Null while still checking.</param>
    /// <param name="title">The line over them.</param>
    /// <param name="reason">The sentence under a warning, on the card alone.</param>
    void SetState(string words, SummaryLevel? level, IReadOnlyList<TrayNumber>? today, string title = "Today", string reason = "");

    /// <summary>The icon stays the caller's: it is not disposed here.</summary>
    void SetIcon(System.Drawing.Icon icon);

    /// <summary>Replaces the menu; <paramref name="choose"/> gets the command of the entry the person picks.</summary>
    void SetMenu(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> choose);

    void Notify(string title, string text);
}

/// <summary>Ticks on the UI thread.</summary>
internal interface ITrayTimer : IDisposable
{
    event Action? Tick;

    bool IsEnabled { get; }

    void Start();

    void Stop();
}

/// <summary>What the tray asks the app to do when the person picks a menu entry.</summary>
/// <param name="WindowOpen">Whether the main window is open; then the window asks the proxy, not the tray.</param>
/// <param name="PutRight">Start sharing where something has to be put right first: in the main window, since Windows asks for
/// permission.</param>
internal sealed record TrayActions(Func<bool> WindowOpen, Action Open, Action Settings, Action About, Action Exit, Action? PutRight = null, Action? Connections = null);

/// <summary>What <see cref="TrayHost"/> reaches the outside through. A test swaps each part.</summary>
/// <param name="Look">What the icon has to be drawn for now.</param>
/// <param name="MakeIcon">Draws the icon for a level, or with no badge for none (still checking).</param>
/// <param name="Settle">How long to wait after a menu choice before asking the proxy what it did.</param>
/// <param name="Now">The clock the tray's readings are stamped with (null: the real one).</param>
/// <param name="Probe">Asks Windows about sharing's service (null: never asked); only while nothing answers, at most every
/// <see cref="ProbeInterval"/>.</param>
/// <param name="Program">Looks at sharing's program file (null: never looked at), when Windows says sharing is stopped or could not find
/// the program.</param>
/// <param name="Details">What more there is to know about the service in the state <paramref name="Probe"/> found (null: nothing).</param>
/// <param name="IsFolderOpen">Whether others can change sharing's folder (null: never looked at), at each Start.</param>
internal sealed record TrayParts(
    ITrayIcon Icon,
    ITrayTimer Timer,
    Func<CancellationToken, Task<SnowflakeReading?>> Read,
    Func<ControlAction, CancellationToken, Task<ControlResult>> Control,
    Func<TrayLook> Look,
    Func<SummaryLevel?, TrayLook, System.Drawing.Icon> MakeIcon,
    TimeSpan Settle,
    Func<DateTimeOffset>? Now = null,
    Func<CancellationToken, Task<ControlResult>>? Probe = null,
    Func<CancellationToken, Task<SharingProgramState>>? Program = null,
    Func<ControlResult, CancellationToken, Task<ServiceDetails>>? Details = null,
    Func<Task<bool>>? IsFolderOpen = null)
{
    /// <summary>The window's own pace.</summary>
    internal static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(30);

    /// <summary>While the window is closed.</summary>
    internal static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(30);

    internal static TrayParts Real() => new(
        PjTrayIcon.Real(),
        new DispatcherTrayTimer(PollEvery),
        SnowflakeProxy.ReadAsync,
        SnowflakeServiceControl.SwitchAsync,
        TrayLook.Current,
        TrayIconImage.RenderIcon,
        TimeSpan.FromMilliseconds(1500),   // the service takes a moment to change its page
        null,
        cancel => SnowflakeServiceControl.ProbeAsync(cancel: cancel),
        SharingProgramReader.ReadAsync,
        SnowflakeServiceControl.DetailsAsync,
        () => SharingProgramReader.IsFolderOpenAsync(helperFollows: false));
}

internal interface ITrayHost : Sgc.Shell.IShellTray;

internal sealed class DispatcherTrayTimer : ITrayTimer
{
    private readonly DispatcherTimer _timer;

    internal DispatcherTrayTimer(TimeSpan every)
    {
        _timer = new DispatcherTimer { Interval = every };
        _timer.Tick += (_, _) => Tick?.Invoke();
    }

    /// <inheritdoc />
    public event Action? Tick;

    /// <inheritdoc />
    public bool IsEnabled => _timer.IsEnabled;

    /// <inheritdoc />
    public void Start() => _timer.Start();

    /// <inheritdoc />
    public void Stop() => _timer.Stop();

    /// <inheritdoc />
    public void Dispose() => _timer.Stop();
}
