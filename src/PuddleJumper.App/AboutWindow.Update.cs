// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

public partial class AboutWindow
{
    /// <summary>Shared with the main window and the tray.</summary>
    internal ReleaseNews News { get; }

    private readonly EventHandler _updateChanged;

    internal static string UpdateText(ReleaseVersion newer) => "Update to " + newer;

    /// <summary>For a copy that cannot update itself: the button opens the download page.</summary>
    internal static string GetVersionText(ReleaseVersion newer) => "Get newer version " + newer;

    /// <summary>This copy cannot update itself, or the setup could not be started.</summary>
    private bool OnlyThePage => News.Update.Step is UpdateStep.PageOnly or UpdateStep.NotStarted;

    /// <summary>What a screen reader says the button does when it opens the download page.</summary>
    internal const string GetVersionHelp = "Opens the download page in your browser.";

    /// <summary>What a screen reader says the button does when it updates: the main window's words.</summary>
    internal const string UpdateHelp = "Downloads it, then opens setup.";

    /// <summary>The same once the download has come.</summary>
    internal const string InstallHelp = "Opens setup.";

    private readonly INotice _notice;   // the update in words, the same as the main window's

    private readonly Action _noticeDone;

    private string? _toldOfUpdate;           // what was last said of it under the button; null when the line there is not of the update

    /// <summary>
    /// Swaps the check button for the one for the newer version, or back. Keyboard focus on the check moves with it, so a screen reader
    /// reads the new button.
    /// </summary>
    private void ShowNewer()
    {
        UpdateStep step = News.Update.Step;
        ReleaseVersion? newer = step == UpdateStep.None ? null : News.Update.Version;
        bool wasOnCheck = ACheckNew.IsKeyboardFocused || AOpenPage.IsKeyboardFocused || AOpenNew.IsKeyboardFocused;
        bool wasOnGet = AGetNew.IsKeyboardFocused, wasOnCancel = ACancel.IsKeyboardFocused;
        if (newer is not null)
        {
            AGetNew.Content = OnlyThePage ? GetVersionText(newer) : UpdateText(newer);
            AutomationProperties.SetHelpText(AGetNew, OnlyThePage ? GetVersionHelp : step == UpdateStep.Ready ? InstallHelp : UpdateHelp);
            AOpenPage.Visibility = AOpenNew.Visibility = Visibility.Collapsed;
        }
        // on its way already
        AGetNew.IsEnabled = step is not (UpdateStep.Downloading or UpdateStep.SetupStarting or UpdateStep.SetupOpen);
        (newer is null ? ACheckNew : AGetNew).Visibility = Visibility.Visible;   // shown before it takes the focus, so it can
        (newer is null ? AGetNew : ACheckNew).Visibility = Visibility.Collapsed;
        ShowCancel(step == UpdateStep.Downloading ? _notice.Words?.Second : null);
        DressClose();
        Button get = AGetNew.IsEnabled ? AGetNew : AClose;
        if (newer is null) { if (wasOnGet || wasOnCancel) { _ = ACheckNew.Focus(); } }
        else if (wasOnCheck || wasOnGet || (wasOnCancel && ACancel.Visibility != Visibility.Visible)) { _ = get.Focus(); }
        ShowProgress(step);   // said last, as in SaveReportAsync
    }

    /// <summary>The notice's own Cancel, which passes over the second half of a double-click.</summary>
    private void ShowCancel(NoticeLink? cancel)
    {
        ACancel.Visibility = cancel is null ? Visibility.Collapsed : Visibility.Visible;
        if (cancel is null) { return; }
        ACancel.Content = cancel.Label;
        AutomationProperties.SetName(ACancel, cancel.Name);
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        if (News.Update.Step == UpdateStep.Downloading && _notice.Words?.Second is { } cancel) { _notice.Press(cancel); }
    }

    /// <summary>One blue button in the window (<c>DESIGN_SYSTEM.md</c> section 5): the one its state asks for, else Close.</summary>
    private void DressClose()
    {
        bool updateLeads = AGetNew.Visibility == Visibility.Visible && AGetNew.IsEnabled;
        ActionButton.Dress(AClose, removes: false, givesWay: updateLeads || AOpenNew.Visibility == Visibility.Visible);
    }

    /// <summary>
    /// How far the update is, under its button; nothing while it only waits for the press. A screen reader hears each step once, and no
    /// percentages.
    /// </summary>
    private void ShowProgress(UpdateStep step)
    {
        NoticeWords? words = step is UpdateStep.None or UpdateStep.Found or UpdateStep.PageOnly ? null : _notice.Words;
        if (words is null)
        {
            bool told = _toldOfUpdate is not null;
            _toldOfUpdate = null;
            bool isAChecksAnswer = !told && step == UpdateStep.None;
            if (!isAChecksAnswer) { ANewState.Visibility = ANewRow.Visibility = Visibility.Collapsed; }
            if (told) { SayWhatBecameOfIt(step); }
            return;
        }
        if (words.News == _toldOfUpdate) { ANewState.Text = words.Text; return; }   // only the number is another
        _toldOfUpdate = words.News;
        ShowNewState(words.Text, step is UpdateStep.Stopped or UpdateStep.FailedCheck or UpdateStep.NoSpace or UpdateStep.NotStarted ? SummaryLevel.Problem : null);
    }

    /// <summary>After an update that came to nothing: the check says why there is none now, and the button says what there is.</summary>
    private void SayWhatBecameOfIt(UpdateStep step)
    {
        if (step == UpdateStep.None) { _ = CheckNewAsync(); }
        else if (!AGetNew.IsKeyboardFocused) { LiveRegion.Announce(AGetNew); }
    }

    /// <summary>When an installer replaced the app while it was open.</summary>
    internal Action OpenNewVersion { get; set; } = UpdatedWhileOpen.OpenNew;

    private Task OpenDownloadPage() => OpenPageAsync(RefusalFixes.DownloadPage);

    private readonly CancellationToken _closing;

    private readonly Action _close;

    private async void OnCheckNew(object sender, RoutedEventArgs e) => await CheckNewAsync();

    /// <summary>Never throws, and says nothing alarming when it cannot check.</summary>
    internal async Task CheckNewAsync()
    {
        if (!ACheckNew.IsEnabled) { return; }
        ACheckNew.IsEnabled = false;
        AOpenPage.Visibility = AOpenNew.Visibility = Visibility.Collapsed;
        DressClose();
        ShowNewState(CheckingText, null);
        string said;
        try
        {
            UpdateAnswer answer = await News.Update.CheckAsync(_closing);   // the main window's line and the tray hear of a newer one too
            if (_closing.IsCancellationRequested) { return; }
            said = answer switch   // "newest" only when that is known; a newer one is shown below
            {
                UpdateAnswer.UpToDate => NewestText,
                UpdateAnswer.OpenAgain => UpdatedWhileOpen.Sentence,
                UpdateAnswer.Withdrawn => WithdrawnText,
                _ => CouldNotCheckText,
            };
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) when (e is not OutOfMemoryException) { said = CouldNotCheckText; }
        finally
        {
            if (!_closing.IsCancellationRequested) { ACheckNew.IsEnabled = true; }
        }
        if (News.Update.Step != UpdateStep.None)
        {
            ShowNewer();
            if (!FocusUnlessMoved(AGetNew)) { LiveRegion.Announce(AGetNew); }   // the pressed button is gone; a person who moved on is told
            return;
        }
        bool openNew = said == UpdatedWhileOpen.Sentence;
        AOpenNew.Visibility = openNew ? Visibility.Visible : Visibility.Collapsed;   // before it takes the focus, so it can
        DressClose();
        _ = FocusUnlessMoved(openNew ? AOpenNew : ACheckNew);   // the check was off while it asked
        ShowNewState(said, said switch { NewestText => SummaryLevel.Good, UpdatedWhileOpen.Sentence => SummaryLevel.Warning, _ => SummaryLevel.Problem });
        AOpenPage.Visibility = said is CouldNotCheckText or WithdrawnText ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Not when the person moved the keyboard while it asked, which can take ten seconds: then false. Where About scrolls, Windows itself
    /// moves it from the pressed button to the scrolling area: that is not the person's doing.
    /// </summary>
    private bool FocusUnlessMoved(Button to)
    {
        if (FocusManager.GetFocusedElement(this) is UIElement { IsEnabled: true, IsVisible: true } now && now != this && now != ACheckNew && now != AScroll) { return now == to; }
        _ = to.Focus();
        return true;
    }

    /// <summary>A shape goes with what went well or wrong, none with what is still going on.</summary>
    private void ShowNewState(string sentence, SummaryLevel? level)
    {
        if (level is { } shape) { ANewMark.Level = shape; }
        ANewMark.Visibility = level is null ? Visibility.Collapsed : Visibility.Visible;
        ANewState.Visibility = ANewRow.Visibility = Visibility.Visible;
        LiveRegion.Say(ANewState, sentence, always: true);
    }

    /// <summary>
    /// Starts the update, whose steps are then said under the button. A copy that cannot update itself opens the download page.
    /// </summary>
    private void OnGetNew(object sender, RoutedEventArgs e)
    {
        if (OnlyThePage) { _ = OpenDownloadPage(); return; }
        AppUpdate update = News.Update;
        _ = update.Step switch
        {
            UpdateStep.Ready => update.InstallAsync(),
            UpdateStep.Found or UpdateStep.Stopped or UpdateStep.FailedCheck or UpdateStep.NoSpace => update.UpdateAsync(),
            _ => Task.CompletedTask,
        };
    }

    private void OnOpenPage(object sender, RoutedEventArgs e) => _ = OpenDownloadPage();
}
