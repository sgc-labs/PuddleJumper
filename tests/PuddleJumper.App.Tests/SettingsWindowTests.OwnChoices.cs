// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests;

// The theme and "Keep on top of other windows", the person's own as the sign-in and new-version choices are; and the speed limit that comes after the window has opened.
public sealed partial class SettingsWindowTests
{
    private static void Choose(SettingsWindow w, string words) => w.ATheme.Choices().Single(c => c.Words == words).Choose();

    [Fact]
    public void TheThemeButtonNamesTheThemeInUseAndListsAllThree() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Equal("Same as Windows", w.ATheme.Words);
        Assert.Equal("Theme", w.ATheme.Label);
        Assert.Equal([("Same as Windows", true), ("Light", false), ("Dark", false)], w.ATheme.Choices().Select(c => (c.Words, c.Chosen == true)));
        Choose(w, "Dark");
        Assert.Equal("Dark", w.ATheme.Words);
        Assert.Equal([false, false, true], w.ATheme.Choices().Select(c => c.Chosen == true));
        Assert.True(w.HasUnsavedChanges);
        Choose(w, "Same as Windows");
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void AThemeIsOnShowAsItIsChosenAndGoesWithoutSave() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ThemeChoice before = AppLook.Theme;
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        Choose(w, "Dark");
        Assert.Equal(ThemeChoice.Dark, AppLook.Theme);
        Choose(w, "Light");
        Assert.Equal(ThemeChoice.Light, AppLook.Theme);
        w.Close();
        Assert.Equal(before, AppLook.Theme);

        Probe p = new();
        w = Make(p);
        Looks.ShowOutOfSight(w);
        try
        {
            Choose(w, "Dark");
            Click(w.ASave);
            Assert.True(Sta.Until(() => p.Closed));
            Assert.Equal(ThemeChoice.Dark, AppLook.Theme);   // saved: it stays
        }
        finally { AppLook.UseTheme(before); }
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void EveryNoteOpensRightUnderItsRow(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        SettingsWindow w = Make(new Probe(), Now with { CapGB = 100, CapSpread = true });
        Looks.ShowOutOfSight(w);
        InfoGlyphButton[] glyphs = [.. Looks.Walk(w).OfType<InfoGlyphButton>().Where(g => g.IsVisible)];
        Assert.True(glyphs.Length >= 7, $"{glyphs.Length} info glyphs");
        Assert.Empty(WindowRules.NotesAwayFromTheirRow(w, glyphs.Select(g => ((ToggleButton)g, (FrameworkElement)Tree.Above<EdgeRow>(g), g.Note))));
        w.Close();
    });

    /// <summary>Windows' settings are listened to only from shown to closed: a window that was made and never shown is held by nothing.</summary>
    [Fact]
    public void ItListensToWindowsOnlyWhileItIsThere() => Sta.Run(() =>
    {
        Make(new Probe()).Close();   // what listens for the whole program does so from the first window on
        int before = Listeners();
        SettingsWindow never = Make(new Probe());
        Assert.Equal(before, Listeners());
        SettingsWindow shown = Make(new Probe());
        Looks.ShowOutOfSight(shown);
        Assert.True(Listeners() > before);   // the count sees one
        shown.Close();
        Assert.Equal(before, Listeners());
        never.Close();
    });

    private static int Listeners()
    {
        System.Reflection.FieldInfo field = typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        return ((Delegate?)field.GetValue(null))?.GetInvocationList().Length ?? 0;
    }

    [Fact]
    public void ThemeAndKeepOnTopAreSavedWithoutTheHelper() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        Choose(w, "Light");
        w.AOnTop.IsChecked = true;
        Assert.Empty(p.ThemeWrites);   // on show, not yet saved
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal([ThemeChoice.Light], p.ThemeWrites);
        Assert.Equal([true], p.OnTopWrites);
        Assert.Empty(p.Saved);
        Assert.Empty(p.SignInWrites);
    });

    [Fact]
    public void ASaveThatDoesNotGoThroughPutsThemeAndKeepOnTopBack() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false, Declined = true };
        SettingsWindow w = Make(p);
        Choose(w, "Dark");
        w.AOnTop.IsChecked = true;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal([ThemeChoice.Dark, ThemeChoice.SameAsWindows], p.ThemeWrites);
        Assert.Equal([true, false], p.OnTopWrites);
        Assert.Equal(SettingsWindow.PermissionNotGiven, w.AProblem.Text);
        Assert.Equal("Dark", w.ATheme.Words);   // still chosen, not saved
        Assert.True(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void ARefusedChoiceIsNamedAndTheOnesBeforeItArePutBack() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { OnTopThrows = new UnauthorizedAccessException() };
        SettingsWindow w = Make(p);
        Choose(w, "Dark");
        w.AOnTop.IsChecked = true;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible));
        Assert.Equal("Windows would not save the on-top choice.", w.AProblem.Text);
        Assert.Equal([ThemeChoice.Dark, ThemeChoice.SameAsWindows], p.ThemeWrites);
        Assert.Empty(p.Saved);
        Assert.False(p.Closed);
        w.Close();

        Probe q = new() { ThemeThrows = new UnauthorizedAccessException() };
        w = Make(q);
        Choose(w, "Dark");
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible));
        Assert.Equal("Windows would not save the theme choice.", w.AProblem.Text);
        w.Close();
    });

    [Fact]
    public void AReplacedCopyChangesNeitherThemeNorKeepOnTop() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        w.ShowUpdatedWhileOpen(replaced: true);
        Assert.False(w.ATheme.IsEnabled || w.AOnTop.IsEnabled);
        w.Close();
    });

    [Fact]
    public void TheWindowOpensBeforeTheSpeedLimitIsKnownAndFillsItIn() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, speed: null);
        TaskCompletionSource<int?> answer = new();
        w.ReadSpeed = () => answer.Task;
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.SharingReads > 0));
        Assert.True(w.IsVisible);
        Assert.False(w.ALimitSpeed.IsEnabled);
        Assert.False(w.ASpeedUnknown.IsVisible);   // it is on its way: nothing went wrong
        Assert.False(w.HasUnsavedChanges);
        answer.SetResult(8);
        Assert.True(Sta.Until(() => w.ALimitSpeed.IsEnabled));
        Assert.True(w.ALimitSpeed.IsChecked);
        Assert.Equal("8", w.ASpeed.Text);
        Assert.True(w.ASpeedGuide.IsVisible);
        Assert.Empty(said);   // read with the window, not said over it
        Assert.False(w.HasUnsavedChanges);
        w.ASpeed.Text = "9";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(9, p.Saved.Single()["rateMbit"].GetInt32());
    });

    [Theory]
    [InlineData(0, false, "10")]
    [InlineData(30, true, "30")]
    public void WithWindowsOldLimitUnreadTheProgramsOwnIsShownAndNotSent(int own, bool on, string number) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { RateMbit = own }, speed: null);
        Assert.Equal((on, number), (w.ALimitSpeed.IsChecked == true, w.ASpeed.Text));   // from the start
        w.ReadSpeed = () => Task.FromResult<int?>(null);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.ASpeedUnknown.IsVisible));
        Assert.Equal((on, number), (w.ALimitSpeed.IsChecked == true, w.ASpeed.Text));   // and once the look is over
        Assert.False(w.ALimitSpeed.IsEnabled);
        w.APeople.Text = "7";
        w.ALimitPeople.IsChecked = true;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.DoesNotContain("rateMbit", p.Saved.Single().Keys);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASpeedLimitThatCannotBeReadIsSaidOnceTheLookIsOver(bool throws) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe(), speed: null);
        w.ReadSpeed = () => throws ? Task.FromException<int?>(new InvalidOperationException()) : Task.FromResult<int?>(null);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.ASpeedUnknown.IsVisible));
        Assert.Equal(SettingsWindow.SpeedUnknownText, w.ASpeedUnknown.Text);
        Assert.False(w.ALimitSpeed.IsEnabled);
        w.Close();
    });
}
