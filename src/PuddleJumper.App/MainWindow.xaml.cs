// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Threading;
using Midway.Core;

namespace PuddleJumper.App;

/// <summary>
/// The main window (issue #169): one sentence on what the proxy is doing, the next step when it is not working,
/// and the people helped and traffic. It asks the local proxy every few seconds while it is on screen, and not at
/// all while it is minimised or hidden.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan NoteFor = TimeSpan.FromSeconds(10);

    private readonly DispatcherTimer _timer = new() { Interval = Every };
    private readonly CancellationToken _closed;
    private bool _asking;
    private bool _acting;
    private ControlAction _action;
    private DateTimeOffset _startPressed = DateTimeOffset.MinValue;
    private bool _notInstalled;
    private bool _shownReading;
    private int _misses;
    private string _note = string.Empty;
    private DateTimeOffset _noteUntil = DateTimeOffset.MinValue;

    /// <summary>Creates the window and shows "looking" until the first answer.</summary>
    public MainWindow()
    {
        InitializeComponent();
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        _timer.Tick += async (_, _) => await AskAsync();
        IsVisibleChanged += (_, _) => Resume();
        StateChanged += (_, _) => Resume();
        Closed += (_, _) =>
        {
            _timer.Stop();
            cancel.Cancel();
            cancel.Dispose();
        };
    }

    /// <summary>Shows a reading (or, when null, that the proxy did not answer). The time is when it was taken.</summary>
    internal void Apply(SnowflakeReading? reading, DateTimeOffset taken)
    {
        // For a moment after Start the proxy has not opened its page yet: say it is starting, not that it is not running.
        bool starting = reading is null && taken - _startPressed < StartGrace;
        // Started, accepted, and still no answer once the grace is over: it did not stay on.
        bool gone = reading is null && !starting && _startPressed > DateTimeOffset.MinValue;
        if (reading is not null) { _startPressed = DateTimeOffset.MinValue; _notInstalled = false; }
        bool notSetUp = reading is null && _notInstalled;
        SnowflakeSummary summary = notSetUp ? SnowflakeSummary.NotSetUp
            : starting ? SnowflakeSummary.StartingUp
            : gone ? SnowflakeSummary.NotStaying
            : SnowflakeSummary.Of(reading, taken);
        string before = AHeadline.Text;
        AHeadline.Text = summary.Headline;
        if (before != summary.Headline && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            // WPF does not raise this by itself when a TextBlock's text changes: a screen reader hears the change only if told.
            UIElementAutomationPeer.CreatePeerForElement(AHeadline)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        // What a button press came to stays for a few seconds, so it can be read, before the next reading replaces it.
        bool noted = _note.Length > 0 && taken < _noteUntil;
        ANextStep.Text = noted ? _note : summary.NextStep;
        ANextStep.Visibility = ANextStep.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ATotals.Text = reading is null ? string.Empty : SnowflakeSummary.Totals(reading);
        ADetails.Text = reading is null ? string.Empty : Details(reading);
        AUpdated.Text = "Updated " + taken.ToLocalTime().ToString("T", CultureInfo.CurrentCulture);
        ADot.Fill = DotBrush(summary.Level);
        _action = starting || notSetUp ? ControlAction.None : SnowflakeServiceControl.ActionFor(reading);
        AAction.Visibility = _action == ControlAction.None ? Visibility.Collapsed : Visibility.Visible;
        AAction.Content = _action switch
        {
            ControlAction.Start => "Start",
            ControlAction.Continue => "Continue",
            _ => "Pause",
        };
        AutomationProperties.SetName(AAction, _action switch
        {
            ControlAction.Start => "Start the proxy",
            ControlAction.Continue => "Continue the proxy",
            _ => "Pause the proxy",
        });
        AAction.IsEnabled = !_acting;
        // The colour is never the only signal: the sentence says it, and a screen reader is told the level too
        // (a shape is often left out of what a screen reader reads, so it is also on the sentence).
        string level = summary.Level switch
        {
            SummaryLevel.Good => "Working",
            SummaryLevel.Paused => "Not helping right now",
            SummaryLevel.Warning => "Working, with a warning",
            _ => "Not working",
        };
        AutomationProperties.SetName(ADot, level);
        AutomationProperties.SetItemStatus(AHeadline, level);
    }

    private static string Details(SnowflakeReading r)
    {
        string nat = r.NatType switch
        {
            "unrestricted" => "Your network works with everyone",
            "restricted" => "Your network works with fewer people",
            _ => "Your network has not been checked yet",
        };
        return string.IsNullOrEmpty(r.Version) ? nat : nat + Environment.NewLine + "Proxy version " + r.Version;
    }

    private static SolidColorBrush DotBrush(SummaryLevel level)
    {
        if (SystemParameters.HighContrast) { return SystemColors.WindowTextBrush; }
        return level switch
        {
            SummaryLevel.Good => new SolidColorBrush(Color.FromRgb(0x2E, 0x9E, 0x5B)),
            SummaryLevel.Warning => new SolidColorBrush(Color.FromRgb(0xB3, 0x6B, 0x00)),
            SummaryLevel.Problem => new SolidColorBrush(Color.FromRgb(0xD0, 0x3B, 0x3B)),
            _ => SystemColors.GrayTextBrush,
        };
    }

    private async void OnAction(object sender, RoutedEventArgs e)
    {
        ControlAction action = _action;
        if (_acting || action == ControlAction.None) { return; }
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused;
        AAction.IsEnabled = false;
        try
        {
            ControlResult result = action switch
            {
                ControlAction.Start => await SnowflakeServiceControl.StartAsync(cancel: _closed),
                ControlAction.Pause => await SnowflakeServiceControl.PauseAsync(cancel: _closed),
                _ => await SnowflakeServiceControl.ContinueAsync(cancel: _closed),
            };
            if (action == ControlAction.Start && result == ControlResult.Done) { NoteStartPressed(DateTimeOffset.Now); }
            if (action == ControlAction.Start && result == ControlResult.NotInstalled) { NoteNotInstalled(); }
            Note(result == ControlResult.NotInstalled ? string.Empty : SnowflakeServiceControl.Sentence(result));   // the window itself says nothing is set up
            await Task.Delay(TimeSpan.FromMilliseconds(1500), _closed);   // the service takes a moment to change what its page says
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        catch (Exception)
        {
            Note(SnowflakeServiceControl.Sentence(ControlResult.Failed));   // never an unhandled exception from a button
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = true;
                if (hadFocus) { _ = AAction.IsVisible ? AAction.Focus() : Focus(); }   // a disabled button loses the keyboard focus; keep it somewhere
            }
        }
    }

    /// <summary>Starting was accepted at this time: say "starting up" for a while, and "did not stay on" if nothing answers after that.</summary>
    internal void NoteStartPressed(DateTimeOffset at)
    {
        _startPressed = at;
        _notInstalled = false;
    }

    /// <summary>Windows says there is no proxy on this PC: until a reading arrives, show that and offer nothing to start.</summary>
    internal void NoteNotInstalled() => _notInstalled = true;

    private void Note(string text)
    {
        _note = text;
        _noteUntil = text.Length == 0 ? DateTimeOffset.MinValue : DateTimeOffset.Now + NoteFor;
    }

    private void Resume()
    {
        bool watching = IsVisible && WindowState != WindowState.Minimized;
        if (!watching) { _timer.Stop(); return; }
        if (_timer.IsEnabled) { return; }
        _timer.Start();
        _ = AskAsync();
    }

    private async Task AskAsync(bool waitIfBusy = false)
    {
        for (int i = 0; waitIfBusy && _asking && i < 40; i++) { await Task.Delay(100, _closed); }   // a poll already under way is older than the change
        if (_asking) { return; }
        _asking = true;
        try
        {
            SnowflakeReading? reading = null;
            try { reading = await SnowflakeProxy.ReadAsync(_closed); }
            catch (OperationCanceledException) { return; }   // the window was closed while it asked
            catch (Exception) { /* a poll that fails in some unexpected way is no reading */ }
            // One missed poll after a good one is not "not running": keep what is shown until the next.
            if (reading is null && _shownReading && _misses < 1) { _misses++; return; }
            _misses = 0;
            _shownReading = reading is not null;
            Apply(reading, DateTimeOffset.Now);   // not inside the catch above: a bug here should show, not hide
        }
        finally
        {
            _asking = false;
        }
    }
}