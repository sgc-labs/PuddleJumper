// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// An update that is started from About: its Cancel, what is said when it comes to nothing, and what a screen reader hears when About
/// opens during one.
/// </summary>
public sealed class AboutUpdateTests
{
    private static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static PjAbout About(UpdateStandIn update) => new(_ => null, Path.GetTempPath(), () => true, new ReleaseNews(update.Update));

    [Fact]
    public void CancelStopsTheDownloadAndGivesTheKeyboardBackToTheUpdate() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Found);
        PjAbout w = About(update);
        Looks.ShowOutOfSight(w);
        Assert.Equal(Visibility.Collapsed, w.ACancel.Visibility);
        Click(w.AGetNew);
        Assert.True(Sta.Until(() => update.Downloads == 1));
        Assert.Equal((Visibility.Visible, "Cancel"), (w.ACancel.Visibility, w.ACancel.Content));
        Assert.Equal("Cancel, the download", System.Windows.Automation.AutomationProperties.GetName(w.ACancel));
        Click(w.ACancel);   // the second half of a double-click
        Assert.Equal(UpdateStep.Downloading, update.Update.Step);
        FocusManager.SetFocusedElement(w, w.ACancel);
        update.Come(40);
        Assert.Same(w.ACancel, Looks.Focused(w));   // a percent more moves nothing
        PjUpdates.Settle();
        Click(w.ACancel);
        Assert.True(Sta.Until(() => update.Update.Step == UpdateStep.Found));
        Assert.Equal((Visibility.Collapsed, Visibility.Collapsed, true), (w.ACancel.Visibility, w.ANewRow.Visibility, w.AGetNew.IsEnabled));
        Assert.Same(w.AGetNew, Looks.Focused(w));
        w.Close();
    });

    [Theory]
    [InlineData("withdrawn", "This is the newest version.")]
    [InlineData("installed by another account", "A newer Puddle Jumper is installed. Open it to make changes.")]
    public void AnUpdateThatIsNoLongerNeededEndsInTheChecksAnswer(string why, string said) => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Found);
        PjAbout w = About(update);
        Looks.ShowOutOfSight(w);
        if (why == "withdrawn") { update.Newest = "0.9.0"; }
        else { update.Installed = "0.9.1"; }
        FocusManager.SetFocusedElement(w, w.AGetNew);
        Click(w.AGetNew);
        Assert.True(Sta.Until(() => w.ANewState.Text == said));
        Assert.Equal((Visibility.Visible, Visibility.Visible, true), (w.ANewRow.Visibility, w.ACheckNew.Visibility, w.ACheckNew.IsEnabled));
        Assert.Equal(why != "withdrawn", w.AOpenNew.IsVisible);
        Assert.Equal(0, update.Downloads);
        w.Close();
    });

    [Fact]
    public void ANewerOneThatCameOutMeanwhileIsOfferedAndSaid() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Found);
        PjAbout w = About(update);
        Looks.ShowOutOfSight(w);
        update.Newest = "0.9.2";
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        Click(w.AGetNew);
        Assert.True(Sta.Until(() => Equals(w.AGetNew.Content, "Update to 0.9.2")));
        Assert.Same(w.AGetNew, said[^1]);
        Assert.Equal((true, 0), (w.AGetNew.IsEnabled, update.Downloads));   // the person says yes to that one first
        w.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenedDuringAnUpdateItSaysSoOnce(bool movesOn) => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Downloading);
        PjAbout w = About(update);
        List<string> said = [];
        using IDisposable watch = LiveRegion.Watch(e => { if (e == w.ANewState) { said.Add(w.ANewState.Text); } });
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        if (movesOn) { update.End(UpdateStep.Stopped); }
        long from = System.Diagnostics.Stopwatch.GetTimestamp();
        Assert.True(Sta.Until(() => System.Diagnostics.Stopwatch.GetElapsedTime(from) >= 2 * LiveRegion.OpeningStep));
        Assert.StartsWith(movesOn ? "The download stopped." : "Downloading version 0.9.1", Assert.Single(said), StringComparison.Ordinal);
        w.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADownloadPageThatDoesNotOpenIsAnsweredWithItsAddress(bool newer) => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        if (newer) { update.GoTo(UpdateStep.PageOnly); }
        else { update.Newest = null; }
        PjAbout w = new(_ => throw new Win32Exception(1155), Path.GetTempPath(), () => true, new ReleaseNews(update.Update));
        if (!newer) { Click(w.ACheckNew); }
        Assert.True(Sta.Until(() => (newer ? w.AGetNew : w.AOpenPage).Visibility == Visibility.Visible));
        Click(newer ? w.AGetNew : w.AOpenPage);
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        Assert.Equal(PjAbout.DidNotOpenText + "\n" + RefusalFixes.DownloadPage, w.AProblem.Text);
        w.Close();
    });
}
