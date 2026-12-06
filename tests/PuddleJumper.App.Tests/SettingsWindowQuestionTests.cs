// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.TestSupport;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

// Issue sgc-labs/Chappaai#311: a question over Settings (or over the main window) holds the window under it. Windows disables the window under a dialog, but UI Automation still reported its buttons
// as enabled and pressed them: Settings' Cancel (now Close) pressed under its own question closed Settings, the question was left without a window and never answered, and the main window then never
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
            Probe = _ => Task.FromResult(ControlResult.Done),
            Read = _ => Task.FromResult<SnowflakeReading?>(new SnowflakeReading { State = ProxyState.Running, NatType = "open", BrokerOk = true, BridgeOk = true }),   // a proxy that is set up and answering: Settings is offered, as the tray's menu offers it
            NewSettingsWindow = (_, _) =>
            {
                SettingsWindow settings = Make(p);
                settings.Confirm = copy => ConfirmWindow.Ask(settings, copy);   // the real question: a window of its own over Settings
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

    /// <summary>Closes the window when disposed, if the test did not already (so a failed assertion leaves no window behind).</summary>
    private static Closer Closing(Window window) => new(window);

    private sealed class Closer : IDisposable
    {
        private readonly Window _window;
        private bool _closed;

        internal Closer(Window window)
        {
            _window = window;
            window.Closed += (_, _) => _closed = true;
        }

        public void Dispose()
        {
            if (!_closed) { _window.Close(); }
        }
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
        Assert.True(w.AClose.IsEnabled && w.ASave.IsEnabled);
        List<string> seen = [];
        bool? stillOpen = null;
        using Stopper driver = Drive(() =>
        {
            if (QuestionOver(w) is not { } question) { return; }
            seen.Add($"close enabled {w.AClose.IsEnabled}, for a screen reader {PeerOf(w.AClose).IsEnabled()}");
            try { Invoke(w.AClose); seen.Add("Close was pressed"); }
            catch (ElementNotEnabledException) { seen.Add("Close cannot be pressed"); }
            try { Invoke(w.ARemove); seen.Add("Remove was pressed"); }
            catch (ElementNotEnabledException) { seen.Add("Remove cannot be pressed"); }
            w.Close();   // asked to close while the question is up
            stillOpen = w.IsVisible;
            question.Close();
        }, () => { Dispatcher.ExitAllFrames(); });
        bool yes = ConfirmWindow.Ask(w, ConfirmCopy.RemoveSharing);
        Assert.False(yes);
        Assert.Equal(["close enabled False, for a screen reader False", "Close cannot be pressed", "Remove cannot be pressed"], seen);
        Assert.Equal(true, stillOpen);                   // Settings did not close under its question
        Assert.True(w.AClose.IsEnabled && w.ASave.IsEnabled && w.ARemove.IsEnabled);   // and it is back as it was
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
        bool yes = main.AskYesNo(ConfirmCopy.TorOnThisPc("Tor is set up on this PC."));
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
                try { Invoke(made[0].AClose); }   // Close, while the question is up
                catch (ElementNotEnabledException) { unreachable = true; }
                stayedOpen = made[0].IsVisible;
                question.Close();                 // the question is answered no
            }
            else if (made.Count == 1 && step == 2 && QuestionOver(made[0]) is null && made[0].IsVisible) { step = 3; Invoke(made[0].AClose); }   // now Close works
            else if (made.Count == 2 && made[1].IsVisible) { made[1].Close(); }   // the second one was shown: that is all this test wants of it
        }, () => { Dispatcher.ExitAllFrames(); });
        Task first = main.OpenSettingsAsync();
        Assert.True(Sta.Until(() => first.IsCompleted, TimeSpan.FromSeconds(20)), "Settings did not close");
        Assert.True(unreachable, "Close could be pressed under the question");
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

    // Issue sgc-labs/Chappaai#325: every window that is open under a question is held, not only the one it was asked from. With Settings open and About shown over the main window (the tray's About),
    // Windows disables Settings under About, but a screen reader's Invoke on Settings' Cancel (now Close) closed Settings under it, and the tray could then open a second Settings inside the first one's wait.
    [Fact]
    public void SettingsIsSwitchedOffForAScreenReaderTooWhileAboutIsShownOverTheMainWindowAndEverythingIsGivenBackAfter() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Probe p = new();
        List<SettingsWindow> made = [];
        PjWindow main = MainWithSettings(p, made.Add);
        using Closer closeMain = Closing(main);
        Func<Window, bool?> real = main.ShowModal;
        main.ShowModal = about => { OutOfSight(about); return real(about); };   // the real wait, with About where nobody sees it
        List<string> seen = [];
        int step = 0;
        bool? settingsOpenUnderAbout = null;
        using Stopper driver = Drive(() =>
        {
            if (made.Count == 1 && made[0].IsVisible && step == 0) { step = 1; main.ShowAbout(); }   // the tray's About, with Settings open: it blocks until About is closed
            else if (made.Count == 1 && step == 1 && main.OwnedWindows.OfType<AboutWindow>().FirstOrDefault(a => a.IsVisible) is { } about)
            {
                step = 2;
                SettingsWindow settings = made[0];
                seen.Add($"Settings' Close for a screen reader {PeerOf(settings.AClose).IsEnabled()}, Save {PeerOf(settings.ASave).IsEnabled()}");
                try { Invoke(settings.AClose); seen.Add("Close was pressed"); }
                catch (ElementNotEnabledException) { seen.Add("Close cannot be pressed"); }
                try { Invoke(settings.ARemove); seen.Add("Remove was pressed"); }
                catch (ElementNotEnabledException) { seen.Add("Remove cannot be pressed"); }
                settings.Close();                                 // asked to close under About
                settingsOpenUnderAbout = settings.IsVisible;
                about.Close();
            }
            else if (made.Count == 1 && step == 2 && made[0].IsVisible && main.OwnedWindows.OfType<AboutWindow>().All(a => !a.IsVisible))
            {
                step = 3;
                SettingsWindow settings = made[0];
                seen.Add($"after About: Close {PeerOf(settings.AClose).IsEnabled()}, Save {PeerOf(settings.ASave).IsEnabled()}, Remove {PeerOf(settings.ARemove).IsEnabled()}, held {ModalOwner.IsHeld(settings)}");
                Invoke(settings.AClose);                         // now it works, and closes Settings
            }
        }, () => { Dispatcher.ExitAllFrames(); });
        Task first = main.OpenSettingsAsync();
        Assert.True(Sta.Until(() => first.IsCompleted, TimeSpan.FromSeconds(20)), "Settings did not close: " + string.Join(" / ", seen));
        Assert.Equal(
        [
            "Settings' Close for a screen reader False, Save False",
            "Close cannot be pressed",
            "Remove cannot be pressed",
            "after About: Close True, Save True, Remove True, held False",
        ], seen);
        Assert.Equal(true, settingsOpenUnderAbout);               // Settings did not close under About
        Assert.False(main.SettingsIsOpen);
        Assert.True(main.AAbout.IsEnabled);                       // and the main window is back, once Settings is closed too
        Assert.False(ModalOwner.IsHeld(main));
        _ = Assert.Single(made);                                  // no second Settings was made
        main.Close();
    });

    [Fact]
    public void AboutShownOverTheMainWindowSwitchesTheMainWindowOffAndGivesItBackWhenClosedWithNothingLeftHeldAnyWay() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Sta.UseDispatcherContext();
        PjWindow main = new() { Read = _ => Task.FromResult<SnowflakeReading?>(null), Probe = _ => Task.FromResult(ControlResult.NotInstalled) };
        Looks.ShowOutOfSight(main);
        using Closer closeMain = Closing(main);
        Func<Window, bool?> real = main.ShowModal;
        bool throwing = false;
        main.ShowModal = about =>
        {
            OutOfSight(about);
            if (!throwing) { return real(about); }
            using (ModalOwner.Hold(about.Owner)) { Assert.False(main.AAbout.IsEnabled); throw new InvalidOperationException("the wait failed"); }   // the hold the real wait takes, ended by an exception
        };
        List<string> seen = [];
        using Stopper driver = Drive(() =>
        {
            if (main.OwnedWindows.OfType<AboutWindow>().FirstOrDefault(a => a.IsVisible) is not { } about) { return; }
            seen.Add($"main enabled {main.AAbout.IsEnabled}, held {ModalOwner.IsHeld(main)}");
            about.Close();
        }, () => { Dispatcher.ExitAllFrames(); });
        main.ShowAbout();                                         // closed the normal way
        Assert.Equal(["main enabled False, held True"], seen);
        Assert.True(main.AAbout.IsEnabled);
        Assert.False(ModalOwner.IsHeld(main));
        throwing = true;                                          // and the wait itself failing
        Assert.Throws<InvalidOperationException>(main.ShowAbout);
        Assert.True(main.AAbout.IsEnabled);
        main.Close();
    });

    [Fact]
    public void AWindowThatIsSwitchedOffOnlyBecauseTheOneAboveIsStaysSwitchedOffByThatAloneAndAWindowWithAValueOfItsOwnGetsItBack() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Sta.UseDispatcherContext();
        // the content has no value of its own and is off only because the window is: after the hold it must not be left off by a value of its own once the window is on again
        System.Windows.Controls.Grid inherited = new();
        Window w = new() { Content = inherited };
        using Closer closeW = Closing(w);
        Looks.ShowOutOfSight(w);
        w.IsEnabled = false;
        Assert.False(inherited.IsEnabled);                        // off only by inheritance
        Assert.Equal(DependencyProperty.UnsetValue, inherited.ReadLocalValue(UIElement.IsEnabledProperty));
        using (ModalOwner.Hold(w)) { Assert.False(inherited.IsEnabled); }
        Assert.Equal(DependencyProperty.UnsetValue, inherited.ReadLocalValue(UIElement.IsEnabledProperty));
        w.IsEnabled = true;
        Assert.True(inherited.IsEnabled);
        w.Close();
        // a content that was switched off by its own value is back exactly so
        System.Windows.Controls.Grid own = new() { IsEnabled = false };
        Window v = new() { Content = own };
        using Closer closeV = Closing(v);
        using (ModalOwner.Hold(v)) { Assert.False(own.IsEnabled); }
        Assert.Equal(false, own.ReadLocalValue(UIElement.IsEnabledProperty));
        Assert.False(own.IsEnabled);
        // and a content with none comes back with none
        System.Windows.Controls.Grid plain = new();
        Window x = new() { Content = plain };
        using Closer closeX = Closing(x);
        using (ModalOwner.Hold(x)) { Assert.False(plain.IsEnabled); }
        Assert.Equal(DependencyProperty.UnsetValue, plain.ReadLocalValue(UIElement.IsEnabledProperty));
        Assert.True(plain.IsEnabled);
    });

    /// <summary>A main window and a window owned by it, both shown where nobody sees them, each with a content that can be switched off.</summary>
    private static (Window Main, System.Windows.Controls.Grid MainContent, Window Settings, System.Windows.Controls.Grid SettingsContent) TwoWindows()
    {
        System.Windows.Controls.Grid mainContent = new() { Children = { new System.Windows.Controls.Button { Content = "m" } } };
        Window main = new() { Content = mainContent, Width = 200, Height = 200 };
        OutOfSight(main);
        main.Show();
        System.Windows.Controls.Grid settingsContent = new() { Children = { new System.Windows.Controls.Button { Content = "s" } } };
        Window settings = new() { Owner = main, Content = settingsContent, Width = 200, Height = 200 };
        OutOfSight(settings);
        settings.Show();
        return (main, mainContent, settings, settingsContent);
    }

    // Issue sgc-labs/Chappaai#325 review: giving the keyboard back is done in the window the question was asked from only. A control's Focus() brings its window forward, so doing it for every window made the
    // main window take the front for a moment (a screen reader announced it) each time a question or About closed over Settings.
    [Fact]
    public void GivingTheWindowsBackNeverBringsAnotherWindowForwardWhileTheOneTheQuestionWasAskedFromKeepsItsKeyboard() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Sta.UseDispatcherContext();
        (Window main, System.Windows.Controls.Grid _, Window settings, System.Windows.Controls.Grid settingsContent) = TwoWindows();
        try
        {
            System.Windows.Controls.Button mainButton = (System.Windows.Controls.Button)((System.Windows.Controls.Grid)main.Content).Children[0];
            System.Windows.Controls.Button settingsButton = (System.Windows.Controls.Button)settingsContent.Children[0];
            _ = mainButton.Focus();
            settings.Activate();
            _ = settingsButton.Focus();
            int mainActivated = 0;
            int mainFocused = 0;
            main.Activated += (_, _) => mainActivated++;
            mainButton.GotKeyboardFocus += (_, _) => mainFocused++;
            IInputElement? keyboardWas = FocusManager.GetFocusedElement(settings);
            IDisposable hold = ModalOwner.Hold(settings);
            Assert.True(ModalOwner.IsHeld(main) && ModalOwner.IsHeld(settings));
            hold.Dispose();
            Assert.Equal(0, mainActivated);                         // the main window was not brought forward
            Assert.Equal(0, mainFocused);                           // and was not given the keyboard
            Assert.Same(keyboardWas, FocusManager.GetFocusedElement(settings));   // the window the question was asked from has its keyboard back
            Assert.False(ModalOwner.IsHeld(main) || ModalOwner.IsHeld(settings));
        }
        finally { settings.Close(); main.Close(); }
    });

    // Issue sgc-labs/Chappaai#325 review: one window failing to come back (a handler of its own throws) must not leave the others, the owner above all, switched off for good.
    [Fact]
    public void AWindowThatFailsToComeBackDoesNotKeepTheOthersSwitchedOffAndTheFailureIsStillToldAndAHoldThatFailsPartWayIsUndone() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Sta.UseDispatcherContext();
        (Window main, System.Windows.Controls.Grid mainContent, Window settings, System.Windows.Controls.Grid settingsContent) = TwoWindows();
        try
        {
            // giving back: the main window's own handler throws when it comes back on (it is given back before the owner, the last held being the first given back)
            DependencyPropertyChangedEventHandler throwsOn = (_, e) => { if ((bool)e.NewValue) { throw new InvalidOperationException("a handler of its own"); } };
            mainContent.IsEnabledChanged += throwsOn;
            IDisposable hold = ModalOwner.Hold(settings);
            Assert.False(mainContent.IsEnabled || settingsContent.IsEnabled);
            _ = Assert.Throws<InvalidOperationException>(hold.Dispose);   // the failure is told ...
            Assert.False(ModalOwner.IsHeld(settings) || ModalOwner.IsHeld(main));   // ... and nothing is held any more, the owner included
            Assert.True(settingsContent.IsEnabled);                  // Settings is back, so it can be closed and pressed
            mainContent.IsEnabledChanged -= throwsOn;
            Assert.True(mainContent.IsEnabled);                      // and the window whose handler threw has its value back too (the handler ran after the change)

            // taking: the main window's handler throws when it goes off, after Settings was already held: Settings is given back, nothing is left held, and the failure is told
            DependencyPropertyChangedEventHandler throwsOff = (_, e) => { if (!(bool)e.NewValue) { throw new InvalidOperationException("a handler of its own"); } };
            mainContent.IsEnabledChanged += throwsOff;
            _ = Assert.Throws<InvalidOperationException>(() => ModalOwner.Hold(settings));
            mainContent.IsEnabledChanged -= throwsOff;
            Assert.False(ModalOwner.IsHeld(settings) || ModalOwner.IsHeld(main));
            Assert.True(settingsContent.IsEnabled && mainContent.IsEnabled);
        }
        finally { settings.Close(); main.Close(); }
    });

    [Fact]
    public void HoldsOnTheSameWindowNestAndAreGivenBackInAnyOrderAndEachOnlyOnce() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        System.Windows.Controls.Grid content = new();
        Window w = new() { Content = content };
        using Closer closeW = Closing(w);
        IDisposable first = ModalOwner.Hold(w);
        IDisposable second = ModalOwner.Hold(w);
        first.Dispose();
        first.Dispose();                                          // a second dispose of the same hold counts for nothing
        Assert.True(ModalOwner.IsHeld(w));
        Assert.False(content.IsEnabled);
        second.Dispose();
        Assert.False(ModalOwner.IsHeld(w));
        Assert.True(content.IsEnabled);
    });
}
