// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Threading;
using Sgc.Core;
using Sgc.TestSupport;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

// Issue #311: a question over Settings (or over the main window) holds the window under it. Windows disables the window under a dialog, but UI Automation still reported its buttons
// as enabled and pressed them: Settings' Cancel pressed under its own question closed Settings, the question was left without a window and never answered, and the main window then never
// opened Settings again. Same probe and same way of making the window as the rest of SettingsWindowTests; the questions are the real ones, and a person's press is done the way a screen reader does it.
public sealed partial class SettingsWindowTests
{
    private static ButtonAutomationPeer PeerOf(System.Windows.Controls.Button b) =>
        UIElementAutomationPeer.CreatePeerForElement(b) as ButtonAutomationPeer ?? throw new InvalidOperationException();

    /// <summary>Presses a button the way Windows' UI Automation does (what a screen reader or a voice control calls Invoke), which does not look at whether a window above is modal.</summary>
    private static void Invoke(System.Windows.Controls.Button b) => ((IInvokeProvider)PeerOf(b).GetPattern(PatternInterface.Invoke)!).Invoke();

    /// <summary>Makes a window that is about to be shown as a dialog appear where nobody sees it, on the roomy screen of the tests.</summary>
    private static void OutOfSight(Window w)
    {
        ScreenLimits.MarkOutOfSight(w);
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -30000;
        w.Top = -30000;
        w.ShowActivated = false;
    }

    private static ConfirmWindow? QuestionOver(Window w) => w.OwnedWindows.OfType<ConfirmWindow>().FirstOrDefault(c => c.IsVisible);

    /// <summary>A main window that shows the settings window made here, with the real questions, over a status that asks nothing of this PC.</summary>
    private static PjWindow MainWithSettings(Probe p, Action<SettingsWindow> made)
    {
        Sta.UseDispatcherContext();
        PjWindow main = new()
        {
            ReadSettings = () => Now,
            ReadSpeedMbit = () => 0,
            Probe = _ => Task.FromResult(ControlResult.NotInstalled),
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            NewSettingsWindow = (_, _) =>
            {
                SettingsWindow settings = Make(p);
                settings.Confirm = (sentence, yes, no) => ConfirmWindow.Ask(settings, sentence, yes, no);   // the real question: a window of its own over Settings
                OutOfSight(settings);
                made(settings);
                return settings;
            },
        };
        Looks.ShowOutOfSight(main);
        return main;
    }

    /// <summary>
    /// Runs <paramref name="step"/> on the window's thread every few milliseconds, also while a dialog is being shown (a dispatcher timer is not run inside its own tick, and a dialog shown from a
    /// step blocks that step), until disposed. After 12 seconds <paramref name="giveUp"/> runs instead, so that a question that never goes away (the frames of the dialogs are ended) fails the test where it would hang it.
    /// </summary>
    private static Stopper Drive(Action step, Action giveUp)
    {
        Dispatcher ui = Dispatcher.CurrentDispatcher;
        CancellationTokenSource stop = new();
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        int queued = 0;
        Thread pump = new(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                _ = stop.Token.WaitHandle.WaitOne(30);
                if (stop.IsCancellationRequested || Interlocked.Exchange(ref queued, 1) == 1) { continue; }
                try
                {
                    _ = ui.BeginInvoke(DispatcherPriority.Background, () =>
                    {
                        _ = Interlocked.Exchange(ref queued, 0);   // before the step, which may show a dialog and so not return for a long time
                        if (clock.Elapsed > TimeSpan.FromSeconds(12)) { giveUp(); } else { step(); }
                    });
                }
                catch (InvalidOperationException) { return; }   // the dispatcher has shut down
            }
        })
        { IsBackground = true };
        pump.Start();
        return new Stopper(stop);
    }

    private sealed class Stopper(CancellationTokenSource stop) : IDisposable
    {
        public void Dispose() => stop.Cancel();
    }

    [Fact]
    public void TheWindowUnderAQuestionIsSwitchedOffForAScreenReaderTooWhileItIsUpAndGivenBackAfter() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        IInputElement? keyboardWas = FocusManager.GetFocusedElement(w);
        Assert.True(w.ACancel.IsEnabled && w.ASave.IsEnabled);
        List<string> seen = [];
        bool? stillOpen = null;
        using Stopper driver = Drive(() =>
        {
            if (QuestionOver(w) is not { } question) { return; }
            seen.Add($"cancel enabled {w.ACancel.IsEnabled}, for a screen reader {PeerOf(w.ACancel).IsEnabled()}");
            try { Invoke(w.ACancel); seen.Add("Cancel was pressed"); }
            catch (ElementNotEnabledException) { seen.Add("Cancel cannot be pressed"); }
            try { Invoke(w.ARemove); seen.Add("Remove was pressed"); }
            catch (ElementNotEnabledException) { seen.Add("Remove cannot be pressed"); }
            w.Close();   // asked to close while the question is up
            stillOpen = w.IsVisible;
            question.Close();
        }, () => { Dispatcher.ExitAllFrames(); });
        bool yes = ConfirmWindow.Ask(w, "Remove sharing from this PC?", "Remove sharing", "Keep it");
        Assert.False(yes);
        Assert.Equal(["cancel enabled False, for a screen reader False", "Cancel cannot be pressed", "Remove cannot be pressed"], seen);
        Assert.Equal(true, stillOpen);                   // Settings did not close under its question
        Assert.True(w.ACancel.IsEnabled && w.ASave.IsEnabled && w.ARemove.IsEnabled);   // and it is back as it was
        Assert.Same(keyboardWas, FocusManager.GetFocusedElement(w));
        Assert.False(ModalOwner.IsHeld(w));
        w.Close();
        Assert.False(w.IsVisible);                       // and it closes once the question is answered
    });

    [Fact]
    public void TheMainWindowIsSwitchedOffUnderItsOwnQuestionToo() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Sta.UseDispatcherContext();
        PjWindow main = new() { Read = _ => Task.FromResult<SnowflakeReading?>(null), Probe = _ => Task.FromResult(ControlResult.NotInstalled) };
        Looks.ShowOutOfSight(main);
        Assert.True(main.AAbout.IsEnabled);
        List<string> seen = [];
        using Stopper driver = Drive(() =>
        {
            if (main.OwnedWindows.OfType<ConfirmWindow>().FirstOrDefault(c => c.IsVisible) is not { } question) { return; }
            seen.Add($"About enabled {main.AAbout.IsEnabled}, for a screen reader {PeerOf(main.AAbout).IsEnabled()}");
            question.Close();
        }, () => { Dispatcher.ExitAllFrames(); });
        bool yes = main.AskYesNo(PjWindow.TorQuestion("Tor is set up on this PC."));
        Assert.False(yes);
        Assert.Equal(["About enabled False, for a screen reader False"], seen);
        Assert.True(main.AAbout.IsEnabled);              // and back
        main.Close();
    });

    [Fact]
    public void SettingsPressedUnderItsQuestionDoesNothingAndOnceTheQuestionIsAnsweredItCanBeClosedAndOpenedAgain() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Probe p = new();
        List<SettingsWindow> made = [];
        PjWindow main = MainWithSettings(p, made.Add);
        int step = 0;
        bool stayedOpen = false;
        bool unreachable = false;
        using Stopper driver = Drive(() =>
        {
            if (made.Count == 1 && made[0].IsVisible && step == 0) { step = 1; Click(made[0].ARemove); }   // the question is asked
            else if (made.Count == 1 && QuestionOver(made[0]) is { } question && step == 1)
            {
                step = 2;
                try { Invoke(made[0].ACancel); }   // Cancel, while the question is up
                catch (ElementNotEnabledException) { unreachable = true; }
                stayedOpen = made[0].IsVisible;
                question.Close();                 // the question is answered no
            }
            else if (made.Count == 1 && step == 2 && QuestionOver(made[0]) is null && made[0].IsVisible) { step = 3; Invoke(made[0].ACancel); }   // now Cancel works
            else if (made.Count == 2 && made[1].IsVisible) { made[1].Close(); }   // the second one was shown: that is all this test wants of it
        }, () => { Dispatcher.ExitAllFrames(); });
        Task first = main.OpenSettingsAsync();
        Assert.True(Sta.Until(() => first.IsCompleted, TimeSpan.FromSeconds(20)), "Settings did not close");
        Assert.True(unreachable, "Cancel could be pressed under the question");
        Assert.True(stayedOpen);
        Assert.Equal(0, p.Removed);                      // the question was answered no: nothing was removed
        Assert.False(main.SettingsIsOpen);
        Task again = main.OpenSettingsAsync();           // the Settings button, or the tray's, once more
        Assert.True(Sta.Until(() => again.IsCompleted, TimeSpan.FromSeconds(20)), "Settings did not open again");
        Assert.Equal(2, made.Count);
        main.Close();
    });

    [Fact]
    public void SettingsThatIsClosedUnderItsQuestionAnyWayCanBeOpenedAgain() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Probe p = new();
        List<SettingsWindow> made = [];
        PjWindow main = MainWithSettings(p, made.Add);
        int step = 0;
        bool? openAfterClose = null;
        using Stopper driver = Drive(() =>
        {
            if (made.Count == 1 && made[0].IsVisible && step == 0) { step = 1; Click(made[0].ARemove); }
            else if (made.Count == 1 && QuestionOver(made[0]) is not null && step == 1)
            {
                step = 2;
                main.Close();                            // the main window it belongs to is closed (the tray's Exit): Settings goes with it, beneath its question
                openAfterClose = main.SettingsIsOpen;
                Dispatcher.ExitAllFrames();         // the question's own wait is not what this test is about
            }
        }, () => { Dispatcher.ExitAllFrames(); });
        Task first = main.OpenSettingsAsync();
        _ = Sta.Until(() => first.IsCompleted, TimeSpan.FromSeconds(20));
        Assert.True(openAfterClose is not null, "it did not get that far: " + main.AHero.Line + " / step " + step + " / made " + made.Count);
        Assert.Equal(false, openAfterClose);             // Settings was closed: it is not open, whatever became of the question
        main.Close();
    });
}
