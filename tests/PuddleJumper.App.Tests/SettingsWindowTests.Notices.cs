// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

// What stands above the choices in Settings: the notice that this copy was replaced, and the note after a settings reset with the save that ends the wait.
public sealed partial class SettingsWindowTests
{
    private static SettingsWindow AfterReset(Probe p, SnowflakeSettings? now = null, int? speed = 0)
    {
        SettingsWindow w = Make(p, now, speed);
        w.AfterReset();
        return w;
    }

    [Fact]
    public void WithNothingToSayTheChoicesReachTheFooter() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        Assert.Equal(0, w.AStrips.ActualHeight);   // or a card scrolled down is cut off above an empty strip
        w.Say("Nothing was changed.", isProblem: true);
        Looks.Settle(w);
        Assert.True(w.AStrips.ActualHeight > 24, "the message has no room above and below it");
        w.Close();
    });

    [Fact]
    public void AfterAResetTheNoteSaysWhatToDoAndTheKeyboardStartsAtTheDataLimit() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = AfterReset(new Probe());
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        Looks.ShowOutOfSight(w);
        Assert.True(w.AReset.IsVisible);
        Assert.Equal("Settings were reset. Check the data limit, then press Save.", w.AResetText.Text);
        Assert.DoesNotContain(w.AResetText, said);   // a screen reader would drop it here: it says the window's name
        Assert.True(Sta.Until(() => said.Contains(w.AResetText)));   // the keyboard is below it
        Assert.False(w.AResetWait.IsVisible);
        Assert.False(InsideScroller(w.AReset));
        Assert.Same(w.ALimitMonth, Looks.Focused(w));
        Assert.True(w.ASave.IsEnabled);
        w.Close();
    });

    [Fact]
    public void ASaveAfterAResetSendsEverySettingThoughNothingWasChanged() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = SharingRead(AfterReset(p, Now with { Capacity = 10, CapGB = 0 }, speed: 8));
        Looks.ShowOutOfSight(w);
        Assert.False(w.HasUnsavedChanges);   // looking is no change: closing asks nothing
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        IReadOnlyDictionary<string, JsonElement> sent = p.Saved.Single();
        Assert.Equal(["afterReset", "capDay", "capGB", "capSpread", "capacity", "keepLogs", "pauseOnBattery", "pauseOnMetered", "rateMbit"], sent.Keys.Order(StringComparer.Ordinal));
        Assert.True(sent["afterReset"].GetBoolean());
        Assert.Equal((0, 10, 8), (sent["capGB"].GetInt32(), sent["capacity"].GetInt32(), sent["rateMbit"].GetInt32()));
        Assert.Empty(p.Asked);
    });

    /// <summary>The whole way out of a reset: nothing starts before the save, and one save of what the window shows is enough.</summary>
    [Fact]
    public void AfterAResetSettingsFromTheMainWindowSavedUnchangedLetSharingStart() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        bool Waits() => !p.Saved.Any(c => c.ContainsKey("afterReset"));
        ControlAction? started = null;
        MainWindow main = new(new Core.ProxyStatus { AccountCanApprove = true })
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(ControlResult.NotRunning),
            Details = (_, _) => Task.FromResult(new ServiceDetails(Stop: Waits() ? new StopFound(true, null, SettingsReset: true) : null)),
            ReadSettings = () => null,
            ReadSpeedMbit = () => 0,
            Settle = TimeSpan.Zero,
            RunAction = (action, _) => { started = action; return Task.FromResult(Waits() ? ControlResult.DidNotStart : ControlResult.Done); },
            NewSettingsWindow = settings => Make(p, settings, null),
        };
        void Look() { Task poll = main.PollAsync(); Assert.True(Sta.Until(() => poll.IsCompleted)); }
        main.ShowSettings = (settings, speed) =>
        {
            SettingsWindow w = main.MakeSettingsWindow(settings, speed);
            Looks.ShowOutOfSight(w);
            Assert.True(w.ResetLeads);
            Assert.True(Sta.Until(() => w.ASave.IsEnabled));
            Click(w.ASave);
            Assert.True(Sta.Until(() => p.Closed));
        };
        Look();
        Assert.Equal(MainWindow.OpenSettingsLabel, main.AAction.Content);
        Click(main.AAction);
        Assert.True(Sta.Until(() => p.Closed));
        _ = Assert.Single(p.Saved);
        Assert.Null(started);   // a save shares nothing
        Look();
        Assert.Equal("Start sharing", main.AAction.Content);
        Click(main.AAction);
        Assert.True(Sta.Until(() => started is not null));
        Assert.NotEqual(SnowflakeSummary.SettingsWereReset.Headline, main.AHero.Headline);
        main.Close();
        Probe later = new();
        MainWindow plain = new() { NewSettingsWindow = settings => Make(later, settings, null) };
        SettingsWindow usual = plain.MakeSettingsWindow(Now, () => Task.FromResult<int?>(0));
        Assert.False(usual.ResetLeads);
        usual.Close();
        plain.Close();
    });

    [Fact]
    public void WithAnEarlierSharingProgramASaveAfterAResetLeavesOutWhatThatProgramRefuses() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpdateReady };
        SettingsWindow w = AfterReset(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.SharingReads > 0));
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.DoesNotContain("pauseOnMetered", p.Saved.Single().Keys);
        Assert.DoesNotContain("rateMbit", p.Saved.Single().Keys);
        Assert.Contains("afterReset", p.Saved.Single().Keys);
    });

    [Fact]
    public void AfterAResetSaveWaitsUntilWhatItSendsIsKnown() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        TaskCompletionSource<SharingProgramState> program = new();
        TaskCompletionSource<int?> speed = new();
        SettingsWindow w = AfterReset(p);
        w.ReadSharingProgram = _ => program.Task;
        w.ReadSpeed = () => speed.Task;
        Looks.ShowOutOfSight(w);
        Assert.False(w.ASave.IsEnabled);
        w.ALimitPeople.IsChecked = w.ALimitPeople.IsChecked != true;   // a change does not turn it on either
        Assert.False(w.ASave.IsEnabled);
        Click(w.ASave);
        program.SetResult(SharingProgramState.UpToDate);
        Looks.Settle(w);
        Assert.False(w.ASave.IsEnabled);   // the speed is still to come
        Click(w.ASave);
        Assert.Empty(p.Saved);
        speed.SetResult(8);
        Assert.True(Sta.Until(() => w.ASave.IsEnabled));
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Contains("pauseOnMetered", p.Saved.Single().Keys);
        Assert.Equal(8, p.Saved.Single()["rateMbit"].GetInt32());
    });

    [Fact]
    public void WithNoResetSaveWaitsForNoLook() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        w.ReadSharingProgram = _ => new TaskCompletionSource<SharingProgramState>().Task;
        Looks.ShowOutOfSight(w);
        Assert.True(w.ASave.IsEnabled);
        w.Close();
    });

    /// <summary>The file can still hold a limit that this account may not read, and the save sends every value shown.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AfterAResetTheNoteSaysWhenTheSettingsShownAreNotTheSavedOnes(bool unseen) => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        w.NotTheSavedOnes = unseen;
        w.AfterReset();
        Assert.Equal(unseen ? "This account cannot see the saved settings. Check these, then press Save to replace them." : SettingsWindow.AfterResetText, w.AResetText.Text);
    });

    [Fact]
    public void WhileSaveWaitsForTheLimitsTheNoteSaysWhy() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TaskCompletionSource<int?> speed = new();
        SettingsWindow w = AfterReset(new Probe(), speed: null);
        w.ReadSpeed = () => speed.Task;
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        Looks.ShowOutOfSight(w);
        Assert.False(w.ASave.IsEnabled || w.AResetWait.IsVisible);   // nothing is said of a wait of a moment
        Assert.True(Sta.Until(() => w.AResetWait.IsVisible));
        Assert.Equal("Save works once the limits are read.", w.AResetWait.Text);
        Assert.Contains(w.AResetWait, said);
        speed.SetResult(null);
        Assert.True(Sta.Until(() => w.ASave.IsEnabled));
        Assert.False(w.AResetWait.IsVisible);
        w.Close();
    });

    [Fact]
    public void ALowerPeopleLimitAfterAResetWarnsOfNobodyMoving() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = AfterReset(p, Now with { Capacity = 10 });
        w.APeople.Text = "5";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.Asked);   // sharing is stopped: there is nobody to move
        Assert.Equal(5, p.Saved.Single()["capacity"].GetInt32());
    });

    [Fact]
    public void ASaveThatDoesNotGoThroughKeepsTheNote() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false, Declined = true };
        SettingsWindow w = AfterReset(p);
        Looks.ShowOutOfSight(w);
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.True(w.AReset.IsVisible);
        p.SaveDone = true;
        p.Declined = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Contains("afterReset", p.Saved[^1].Keys);
    });

    [Fact]
    public void AStandardAccountIsNotAskedForTheSaveItCannotMake() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        foreach (bool first in (ReadOnlySpan<bool>)[true, false])
        {
            Probe p = new();
            SettingsWindow w = Make(p);
            if (first) { w.ForStandardAccount(); w.AfterReset(); }
            else { w.AfterReset(); w.ForStandardAccount(); }
            Looks.ShowOutOfSight(w);
            Assert.False(w.AReset.IsVisible);
            Assert.Same(w.ATheme, Looks.Focused(w));
            w.AOnTop.IsChecked = w.AOnTop.IsChecked != true;
            Click(w.ASave);
            Assert.True(Sta.Until(() => p.Closed));
            Assert.Single(p.OnTopWrites);
            Assert.Empty(p.Saved);
        }
    });

    [Fact]
    public void ACopyReplacedWhileOpenSaysThatInPlaceOfTheReset() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        p.Version.Replaced = true;
        SettingsWindow w = AfterReset(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AStale.IsVisible));
        Assert.False(w.AReset.IsVisible);   // one notice: nothing can be saved from this copy
        w.Close();
    });

    /// <summary>
    /// A card scrolled up is cut off 12 below a notice, never right against it, wherever the choices are scrolled to; and with the choices at their top the heading stands 24 below the notice.
    /// Without a notice the heading keeps its 24 from the bar.
    /// </summary>
    [Theory]
    [InlineData("replaced", 100)]
    [InlineData("replaced", 225)]
    [InlineData("reset", 100)]
    [InlineData("reset", 225)]
    public void ANoticeKeepsItsRoomWhereverTheChoicesAreScrolled(string which, int percent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        TextBlock heading = Looks.Walk(w).OfType<TextBlock>().First(t => t.Text == "Settings" && System.Windows.Automation.AutomationProperties.GetHeadingLevel(t) == System.Windows.Automation.AutomationHeadingLevel.Level1);
        Assert.Equal(24, InClient(heading, w).Top, 0.6);

        if (which == "reset") { w.AfterReset(); }
        else { w.ShowUpdatedWhileOpen(replaced: true); }
        w.UpdateLayout();
        FrameworkElement notice = which == "reset" ? w.AReset : w.AStale;
        Assert.True(notice.IsVisible);
        Assert.True(w.AScroll.ScrollableHeight > 100, "the choices do not scroll, so this proves nothing");
        w.AScroll.ScrollToTop();
        w.UpdateLayout();
        Assert.Equal(24, InClient(heading, w).Top - InClient(notice, w).Bottom, 0.6);
        foreach (double part in (ReadOnlySpan<double>)[0, 0.5, 1])
        {
            w.AScroll.ScrollToVerticalOffset(w.AScroll.ScrollableHeight * part);
            w.UpdateLayout();
            Assert.Equal(12, InClient(w.AScroll, w).Top - InClient(notice, w).Bottom, 0.6);   // the scroller's own edge, where a card is cut off
        }
        w.Close();
    });

    [Fact]
    public void EveryWrongNumberIsMarkedAtOnceAndTheKeyboardGoesToTheFirst() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = SharingRead(Make(p, Now with { Capacity = 10, CapGB = 50, CapSpread = true }));
        w.ALimitSpeed.IsChecked = true;
        Looks.ShowOutOfSight(w);
        (TextBox Box, FrameworkElement Row, TextBlock Text, string Wrong, string Said)[] boxes =
        [
            (w.APeople, w.APeopleError, w.APeopleErrorText, "0", "Type a number from 1 to 200."),
            (w.AGB, w.AGBError, w.AGBErrorText, "2.5", "Type a number from 1 to 999999."),
            (w.ADay, w.ADayError, w.ADayErrorText, "31", "Type a day from 1 to 28."),
            (w.ASpeed, w.ASpeedError, w.ASpeedErrorText, "x", "Type a number from 1 to 10000."),
        ];
        foreach ((TextBox box, _, _, string wrong, _) in boxes.Reverse()) { box.Text = wrong; }
        w.UpdateLayout();
        Assert.All(boxes, b =>
        {
            Assert.True(b.Row.IsVisible, b.Box.Name + " has nothing under it");
            Assert.Equal(b.Said, b.Text.Text);
            Assert.True(Sgc.Shell.Design.InputError.GetHasError(b.Box));
        });
        Assert.False(w.ASave.IsEnabled);
        w.AKeepLogs.IsChecked = false;
        Click(w.ADeleteLogs);   // it saves too, so the numbers stop it
        Assert.Same(w.APeople, Looks.Focused(w));
        w.APeople.Text = "5";
        w.UpdateLayout();
        Assert.False(w.APeopleError.IsVisible);
        Assert.True(w.AGBError.IsVisible && w.ADayError.IsVisible && w.ASpeedError.IsVisible);
        Assert.False(w.ASave.IsEnabled);
        foreach ((TextBox box, _, _, _, _) in boxes) { box.Text = "7"; }
        Assert.True(w.ASave.IsEnabled);
        Assert.Empty(p.Saved);
        w.Close();
    });
}
