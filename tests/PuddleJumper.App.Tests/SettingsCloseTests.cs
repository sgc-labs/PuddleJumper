// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.TestSupport;
using PjSettings = PuddleJumper.App.SettingsWindow;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Settings ends with Close, not Cancel: opened to look, or to press a removal button, there is nothing to cancel. Close leaves without saving, as
/// Cancel did, and when something was changed and not saved it asks first, whether the person pressed Close, Esc or the title bar's X. A window the program closes
/// itself (after a save or a removal, or with the app) never stops on that question.
/// </summary>
public sealed class SettingsCloseTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private sealed class Run
    {
        public List<ConfirmCopy> Asked { get; } = [];
        public List<IReadOnlyDictionary<string, JsonElement>> Saved { get; } = [];
    }

    private static (PjSettings Window, Run Run) Settings(bool answer)
    {
        Run run = new();
        PjSettings w = new(Now, 0)
        {
            RunSave = c => { run.Saved.Add(c); return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false)); },
            RunRemove = () => Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false)),
            Confirm = copy => { run.Asked.Add(copy); return answer; },
        };
        return (w, run);
    }

    private static ConfirmCopy CloseQuestion => ConfirmWords.CloseUnsaved;

    /// <summary>Shows Settings as the app does (a dialog, out of sight), does <paramref name="act"/> once it is drawn, and says whether that closed it (it is closed by the test either way).</summary>
    private static bool Closed(PjSettings w, Action<PjSettings> act)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -30000;
        w.Top = -30000;
        w.ShowActivated = false;
        bool ended = false;
        w.ContentRendered += (_, _) => _ = w.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            act(w);
            _ = Sta.Until(() => !w.IsVisible, TimeSpan.FromSeconds(2));
            ended = !w.IsVisible;
            if (w.IsVisible) { w.Close(); }   // the program's own close: it asks nothing
        });
        _ = w.ShowDialog();
        return ended;
    }

    private static void PressClose(PjSettings w) => ((IInvokeProvider)new ButtonAutomationPeer(w.AClose).GetPattern(PatternInterface.Invoke)).Invoke();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    private static void PressTitleBarX(PjSettings w) => _ = SendMessage(new WindowInteropHelper(w).Handle, 0x0112, new IntPtr(0xF060), IntPtr.Zero);   // WM_SYSCOMMAND, SC_CLOSE: what the X and Alt+F4 send

    [Fact]
    public void TheButtonSaysCloseAndWhatItDoes() => Sta.Run(() =>
    {
        (PjSettings w, _) = Settings(answer: true);
        Assert.Equal("Close", w.AClose.Content);
        Assert.True(w.AClose.IsCancel && !w.AClose.IsDefault);   // Esc still closes; Enter still saves
        Assert.Equal("Closes this window without saving. Asks first if a change is not saved.", AutomationProperties.GetHelpText(w.AClose));
        w.Close();
    });

    [Fact]
    public void WithNothingChangedCloseClosesAndAsksNothing() => Sta.Run(() =>
    {
        (PjSettings w, Run run) = Settings(answer: false);
        Assert.True(Closed(w, PressClose));
        Assert.Empty(run.Asked);
        Assert.Empty(run.Saved);
    });

    [Fact]
    public void CloseWithAChangeAsksAndGoBackKeepsIt() => Sta.Run(() =>
    {
        (PjSettings w, Run run) = Settings(answer: false);
        bool ended = Closed(w, s =>
        {
            s.APeople.Text = "25";
            PressClose(s);
            _ = Sta.Until(() => run.Asked.Count > 0, TimeSpan.FromSeconds(2));
            Assert.True(s.IsVisible);                 // "Go back": still open
            Assert.Equal("25", s.APeople.Text);       // with the change still there
        });
        Assert.False(ended);
        Assert.Equal([CloseQuestion], run.Asked);     // asked once, and the program's own close at the end asked nothing
        Assert.Empty(run.Saved);
    });

    [Fact]
    public void EscWithAChangeAsksAndClosingSavesNothing() => Sta.Run(() =>
    {
        (PjSettings w, Run run) = Settings(answer: true);
        w.ALimitSpeed.IsChecked = !(w.ALimitSpeed.IsChecked == true);   // a switch is a change too
        Assert.True(Looks.DialogEndedByKey(w, Looks.Esc));
        Assert.Equal([CloseQuestion], run.Asked);
        Assert.Empty(run.Saved);
    });

    [Fact]
    public void WithAChangeTheTitleBarXAsksToo() => Sta.Run(() =>
    {
        (PjSettings w, Run run) = Settings(answer: false);
        bool ended = Closed(w, s =>
        {
            s.ALimitMonth.IsChecked = true;   // a monthly amount counts only while its limit is on
            s.AGB.Text = "7";
            PressTitleBarX(s);
            _ = Sta.Until(() => run.Asked.Count > 0, TimeSpan.FromSeconds(2));
        });
        Assert.False(ended);
        Assert.Equal([CloseQuestion], run.Asked);
    });

    [Fact]
    public void AChangeTypedBackToWhatItWasIsNotAChange() => Sta.Run(() =>
    {
        (PjSettings w, Run run) = Settings(answer: false);
        string was = w.APeople.Text;
        w.APeople.Text = "25";
        Assert.True(w.HasUnsavedChanges);
        w.APeople.Text = was;
        Assert.False(w.HasUnsavedChanges);
        Assert.True(Closed(w, PressClose));
        Assert.Empty(run.Asked);
    });

    /// <summary>Settings with every limit off and spreading off, set here so the tests do not depend on the PC's settings.</summary>
    private static readonly SnowflakeSettings NoLimits = new(0, 12345, 0, 1, true, true);

    private static (PjSettings Window, Run Run) SettingsWithNoLimits(bool answer)
    {
        Run run = new();
        PjSettings w = new(NoLimits, 0)
        {
            Confirm = copy => { run.Asked.Add(copy); return answer; },
        };
        return (w, run);
    }

    [Fact]
    public void ALimitTurnedOnAndOffAgainAsksNothing() => Sta.Run(() =>
    {
        (PjSettings w, Run run) = SettingsWithNoLimits(answer: false);
        w.ALimitPeople.IsChecked = false;
        w.ALimitMonth.IsChecked = false;
        w.ALimitSpeed.IsChecked = true;       // on from off, with a number of its own typed in
        w.ASpeed.Text = "50";
        w.APeople.Text = "30";
        w.ALimitPeople.IsChecked = true;
        Assert.True(w.HasUnsavedChanges);     // on, and different: saving would change it
        w.ALimitSpeed.IsChecked = false;      // off again: its number is not a choice any more
        w.ALimitPeople.IsChecked = false;
        w.AGB.Text = "77";                    // a greyed-out box, edited
        Assert.False(w.HasUnsavedChanges);
        Assert.True(Closed(w, PressClose));
        Assert.Empty(run.Asked);
    });

    [Fact]
    public void AnEqualNumberWrittenDifferentlyAsksNothing() => Sta.Run(() =>
    {
        (PjSettings w, Run run) = Settings(answer: false);
        Assert.Equal("10", w.APeople.Text);
        w.APeople.Text = " 10";
        Assert.False(w.HasUnsavedChanges);
        w.APeople.Text = "010";
        Assert.False(w.HasUnsavedChanges);
        w.APeople.Text = "11";
        Assert.True(w.HasUnsavedChanges);     // a different number still asks
        w.APeople.Text = "010";
        Assert.True(Closed(w, PressClose));
        Assert.Empty(run.Asked);
    });

    [Fact]
    public void ALongNumberIsShownGroupedAndTypedGroupedOrNotItIsTheSameNumber() => Sta.Run(() =>
    {
        PjSettings w = new(new SnowflakeSettings(150, 12345, 12000, 1, true, true), 0) { Confirm = _ => false };
        System.Globalization.CultureInfo culture = System.Globalization.CultureInfo.CurrentCulture;
        Assert.Equal("150", w.APeople.Text);                             // a small number is left as it is
        Assert.Equal((12000).ToString("N0", culture), w.AGB.Text);       // a long one is grouped, like the figures the windows show
        Assert.False(w.HasUnsavedChanges);
        w.AGB.Text = "12000";                                            // the same number typed without the separator
        Assert.False(w.HasUnsavedChanges);
        w.AGB.Text = (12001).ToString("N0", culture);
        Assert.True(w.HasUnsavedChanges);                                // a different number, typed grouped, still counts
    });

    [Fact]
    public void ANumberTypedInWrongAsksButLeavesStripAndBoxAlone() => Sta.Run(() =>
    {
        (PjSettings w, Run run) = Settings(answer: false);
        w.APeople.Text = "ten";
        Assert.True(w.HasUnsavedChanges);
        Assert.NotEqual(Visibility.Visible, w.AProblem.Visibility);   // looking is quiet: no message until Save is pressed (the window is not shown yet, so the property itself is checked)
        Assert.Equal(0, w.APeople.SelectionLength);                    // and what is typed is not selected to type over
        bool ended = Closed(w, s =>
        {
            PressClose(s);
            _ = Sta.Until(() => run.Asked.Count > 0, TimeSpan.FromSeconds(2));
            Assert.False(s.AProblem.IsVisible);                        // asking to close said nothing in the strip
            Assert.NotSame(s.APeople, FocusManager.GetFocusedElement(s));   // nor moved the keyboard to the box
            Assert.Equal(0, s.APeople.SelectionLength);
        });
        Assert.False(ended);
        Assert.Equal([CloseQuestion], run.Asked);
    });

    [Fact]
    public void AYesToDeletingLogsIsForgottenWhenTheSaveIsDeclined() => Sta.Run(() =>
    {
        // logs already off: the button that deletes them asks, the person says yes, then says no to Windows' permission question; nothing in the window differs from what is saved
        List<ConfirmCopy> asked = [];
        int saves = 0;
        PjSettings w = new(Now with { KeepLogs = false }, 0)
        {
            RunSave = _ => { saves++; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(false, null, Undone: false), Declined: true)); },
            RunRemove = () => Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false)),
            Confirm = copy => { asked.Add(copy); return true; },
        };
        bool ended = Closed(w, s =>
        {
            s.ADeleteLogs.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(Sta.Until(() => saves == 1 && s.ASave.IsEnabled, TimeSpan.FromSeconds(2)));   // the save was tried and is over
            Assert.True(s.IsVisible);
            Assert.False(s.HasUnsavedChanges);
            PressClose(s);
        });
        Assert.True(ended);
        Assert.Equal([ConfirmWords.DeleteLogs(ConfirmWords.KeepThem)], asked);   // the close question was not asked
    });

    [Fact]
    public void TheProgramsOwnClosesNeverAsk() => Sta.Run(() =>
    {
        (PjSettings closedByTheApp, Run byTheApp) = Settings(answer: false);
        Assert.True(Closed(closedByTheApp, s => { s.APeople.Text = "25"; s.Close(); }));   // the app ending closes it this way
        Assert.Empty(byTheApp.Asked);

        (PjSettings saved, Run bySave) = Settings(answer: false);
        Assert.True(Closed(saved, s => { s.APeople.Text = "25"; s.ASave.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }));
        Assert.Single(bySave.Saved);                  // saved, and closed after it without the question
        Assert.DoesNotContain(CloseQuestion, bySave.Asked);
    });

    [Fact]
    public void TheQuestionIsShownInTheDesignsWords() => Sta.Run(() =>
    {
        ConfirmCopy copy = ConfirmWords.CloseUnsaved;
        Assert.Equal("Close without saving?", copy.Question);
        Assert.Equal("What you changed in Settings is not saved.", copy.Line);
        Assert.Equal("Close without saving", copy.Yes);
        Assert.Equal("Go back", copy.No);
        Assert.Equal("Goes back to Settings. Your changes are still there.", copy.NoHelp);
    });
}
