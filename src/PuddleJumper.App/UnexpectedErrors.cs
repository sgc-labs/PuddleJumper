// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Threading;

namespace PuddleJumper.App;

/// <summary>A closed list: nothing about the error itself is kept.</summary>
internal enum ErrorSource
{
    /// <summary>A timer tick, a button, or the rest of an async method that was started on the window's thread.</summary>
    Window = 0,

    /// <summary>A task that nobody was waiting for.</summary>
    Task,
}

/// <summary>Allows one notice in each stretch of time, from any thread.</summary>
internal sealed class NoticeLimit
{
    private readonly TimeSpan _every;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();
    private DateTimeOffset? _last;

    internal NoticeLimit(TimeSpan every, Func<DateTimeOffset> clock) => (_every, _clock) = (every, clock);

    /// <summary>True, and the time is noted, when a notice may be shown now.</summary>
    internal bool TryTake()
    {
        DateTimeOffset now = _clock();
        lock (_gate)
        {
            // after a clock is put back the next notice would wait for as long as it was put back: start again from now
            if (_last is { } last && now >= last && now - last < _every) { return false; }
            _last = now;
            return true;
        }
    }
}

/// <summary>
/// An error nobody expected must not end Puddle Jumper: the tray icon is how the person knows that sharing is looked after. It is counted,
/// and said in the tray once an hour at most. Its text and stack are never read, so they reach no message and no file. Never installed in a
/// test host, so a test still sees its own failures.
/// </summary>
internal sealed class UnexpectedErrors : IDisposable
{
    internal const string Notice = "Puddle Jumper hit a problem. If this keeps happening, close it from the tray and open it again.";

    internal static readonly TimeSpan NoticeEvery = TimeSpan.FromHours(1);

    private readonly Action<string> _say;
    private readonly NoticeLimit _limit;
    private readonly int[] _counts = new int[Enum.GetValues<ErrorSource>().Length];
    private readonly List<Action> _undo = [];
    private volatile bool _disposed;

    /// <param name="say">May be called from any thread.</param>
    internal UnexpectedErrors(Action<string> say, NoticeLimit limit) => (_say, _limit) = (say, limit);

    internal int Count => Enum.GetValues<ErrorSource>().Sum(CountOf);

    internal int CountOf(ErrorSource source) => Volatile.Read(ref _counts[(int)source]);

    /// <summary>Calls to <paramref name="say"/> are moved to the window's thread.</summary>
    internal static UnexpectedErrors Install(Dispatcher window, Action<string> say)
    {
        UnexpectedErrors guard = new(text => _ = window.BeginInvoke(() => say(text)), new NoticeLimit(NoticeEvery, () => DateTimeOffset.UtcNow));
        guard.WatchWindow(window);
        guard.WatchTasks();
        return guard;
    }

    /// <summary>Catches what escapes a callback on that thread, and lets the thread carry on.</summary>
    internal void WatchWindow(Dispatcher window)
    {
        window.UnhandledException += OnWindowError;
        _undo.Add(() => window.UnhandledException -= OnWindowError);
    }

    internal void WatchTasks()
    {
        TaskScheduler.UnobservedTaskException += OnTaskError;
        _undo.Add(() => TaskScheduler.UnobservedTaskException -= OnTaskError);
    }

    /// <summary>Never throws: it runs where nothing else could catch it.</summary>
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
