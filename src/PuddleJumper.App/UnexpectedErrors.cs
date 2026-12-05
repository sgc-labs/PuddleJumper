// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Threading;

namespace PuddleJumper.App;

/// <summary>Where an unexpected error came from. A closed list: nothing about the error itself is kept, only which of these it was.</summary>
internal enum ErrorSource
{
    /// <summary>A callback on the window's thread: a timer tick, a button, or the rest of an async method that was started there.</summary>
    Window = 0,

    /// <summary>A background task that nobody was waiting for.</summary>
    Task,
}

/// <summary>
/// Lets something happen at most once in each stretch of time (the tray says "a problem happened" once an hour, not at every failed
/// poll). A plain class with its clock handed in, so a test runs an hour in no time. Safe to call from any thread.
/// </summary>
internal sealed class NoticeLimit
{
    private readonly TimeSpan _every;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();
    private DateTimeOffset? _last;

    /// <summary>Makes a limit that allows one notice in each <paramref name="every"/>.</summary>
    /// <param name="every">The shortest time between two notices.</param>
    /// <param name="clock">The time now; the real one is <see cref="DateTimeOffset.UtcNow"/>.</param>
    internal NoticeLimit(TimeSpan every, Func<DateTimeOffset> clock) => (_every, _clock) = (every, clock);

    /// <summary>Asks for the next notice. True (and the time is noted) when enough time has passed since the last one, or there was none.</summary>
    internal bool TryTake()
    {
        DateTimeOffset now = _clock();
        lock (_gate)
        {
            // A clock that was put back would otherwise keep the next notice waiting for as long as it was put back: start again from now.
            if (_last is { } last && now >= last && now - last < _every) { return false; }
            _last = now;
            return true;
        }
    }
}

/// <summary>
/// The last resort (issue sgc-labs/Chappaai#207): an error nobody expected must not end Puddle Jumper, because the tray icon is how the person knows the
/// proxy is being looked after and the proxy's helper runs unseen. A bug in a timer's callback or in the rest of an async method is
/// caught here, counted, and said once an hour in a tray notification in plain words. The error's own text and stack are never read, so
/// they can reach no message and no file; only <see cref="ErrorSource"/> and a count are kept. (The support log is written only by the
/// elevated helper, in a folder only administrators can change, so the app has nowhere it may write one: see docs\elevated-helper.md.)
/// Installed only by the running app (<see cref="Install"/>), never in a test host, so a test still sees its own failures.
/// </summary>
internal sealed class UnexpectedErrors : IDisposable
{
    /// <summary>What the tray says, once an hour at most. It names About's button as it is written there.</summary>
    internal const string Notice = "Puddle Jumper hit a problem and carried on. If this keeps happening, close it from the tray menu and open it again.";

    /// <summary>The shortest time between two notices.</summary>
    internal static readonly TimeSpan NoticeEvery = TimeSpan.FromHours(1);

    private readonly Action<string> _say;
    private readonly NoticeLimit _limit;
    private readonly int[] _counts = new int[Enum.GetValues<ErrorSource>().Length];
    private readonly List<Action> _undo = [];
    private volatile bool _disposed;

    /// <summary>Makes a guard that says <see cref="Notice"/> through <paramref name="say"/> at the pace <paramref name="limit"/> allows.</summary>
    /// <param name="say">Shows a sentence to the person. It may be called from any thread.</param>
    /// <param name="limit">How often it may.</param>
    internal UnexpectedErrors(Action<string> say, NoticeLimit limit) => (_say, _limit) = (say, limit);

    /// <summary>The errors caught so far, of every kind.</summary>
    internal int Count => Enum.GetValues<ErrorSource>().Sum(CountOf);

    /// <summary>The errors caught so far from one place.</summary>
    internal int CountOf(ErrorSource source) => Volatile.Read(ref _counts[(int)source]);

    /// <summary>Starts the guard on the running app: errors on the window's thread and in forgotten tasks are caught and said to the tray.</summary>
    /// <param name="window">The window thread's dispatcher.</param>
    /// <param name="say">Shows a sentence in the tray; it is moved to the window's thread here.</param>
    internal static UnexpectedErrors Install(Dispatcher window, Action<string> say)
    {
        UnexpectedErrors guard = new(text => _ = window.BeginInvoke(() => say(text)), new NoticeLimit(NoticeEvery, () => DateTimeOffset.UtcNow));
        guard.WatchWindow(window);
        guard.WatchTasks();
        return guard;
    }

    /// <summary>Catches what escapes a callback on <paramref name="window"/>'s thread (an <c>async</c> lambda's too) and lets that thread carry on.</summary>
    internal void WatchWindow(Dispatcher window)
    {
        window.UnhandledException += OnWindowError;
        _undo.Add(() => window.UnhandledException -= OnWindowError);
    }

    /// <summary>Catches the error of a task that failed and that nobody was waiting for.</summary>
    internal void WatchTasks()
    {
        TaskScheduler.UnobservedTaskException += OnTaskError;
        _undo.Add(() => TaskScheduler.UnobservedTaskException -= OnTaskError);
    }

    /// <summary>Counts an error and, if an hour has passed since the last notice, says so. Never throws: it runs where nothing else could catch it.</summary>
    internal void Note(ErrorSource source)
    {
        _ = Interlocked.Increment(ref _counts[(int)source]);
        try
        {
            if (!_disposed && _limit.TryTake()) { _say(Notice); }
        }
        catch (Exception)
        {
            // the notice is a courtesy: failing to show it must not become a second unexpected error
        }
    }

    /// <summary>Stops watching.</summary>
    public void Dispose()
    {
        _disposed = true;
        foreach (Action undo in _undo) { undo(); }
        _undo.Clear();
    }

    private void OnWindowError(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (e.Exception is OutOfMemoryException) { return; }   // not recoverable: let it end the app as it would
        e.Handled = true;
        Note(ErrorSource.Window);
    }

    private void OnTaskError(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        Note(ErrorSource.Task);
    }
}
