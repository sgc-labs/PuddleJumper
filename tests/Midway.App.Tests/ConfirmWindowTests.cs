// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Midway.Shell;
using PjConfirm = PuddleJumper.App.ConfirmWindow;

namespace Midway.App.Tests;

/// <summary>The question Puddle Jumper asks in a window of its own, in place of Windows' message box (issue #196).</summary>
public sealed class ConfirmWindowTests
{
    private static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public void ItShowsTheSentenceAndTwoButtonsThatSayWhatTheyDo() => Sta.Run(() =>
    {
        PjConfirm w = new("Remove it?", "Remove the proxy", "Keep it");
        Assert.Equal("Remove it?", w.AText.Text);
        Assert.Equal("Remove the proxy", w.AYes.Content);
        Assert.Equal("Keep it", w.ANo.Content);
        Assert.Equal("Remove the proxy", AutomationProperties.GetName(w.AYes));
        Assert.Equal("Keep it", AutomationProperties.GetName(w.ANo));
        Assert.NotEmpty(AutomationProperties.GetHelpText(w.AYes));
        Assert.NotEmpty(AutomationProperties.GetHelpText(w.ANo));
        Assert.Equal("Puddle Jumper", w.Title);
        Assert.Equal("Puddle Jumper", AutomationProperties.GetName(w));
        w.Close();
        Assert.Throws<ArgumentException>(() => new PjConfirm(" ", "Yes", "No"));
        Assert.Throws<ArgumentException>(() => new PjConfirm("Sure?", "", "No"));
    });

    [Fact]
    public void EnterAndEscAreTheSafeButtonAndGoingAheadNeedsTheOtherOne() => Sta.Run(() =>
    {
        PjConfirm w = new("Remove it?", "Remove the proxy", "Keep it");
        Assert.True(w.ANo.IsDefault && w.ANo.IsCancel);          // as the message box was: the default is no
        Assert.False(w.AYes.IsDefault || w.AYes.IsCancel);
        Looks.ShowOutOfSight(w);
        Assert.Same(w.ANo, Looks.Focused(w));                    // the keyboard starts on the safe button
        Assert.False(w.Chosen);
        Click(w.AYes);
        Assert.True(w.Chosen);
        Assert.NotEqual(false, Looks.DialogEndedByKey(new PjConfirm("Remove it?", "Remove the proxy", "Keep it"), Looks.Esc));
        PjConfirm entered = new("Remove it?", "Remove the proxy", "Keep it");
        Assert.NotEqual(false, Looks.DialogEndedByKey(entered, Looks.Enter));
        Assert.False(entered.Chosen);                            // Enter said no
    });

    [Fact]
    public void ANoticeHasTheOneButton() => Sta.Run(() =>
    {
        PjConfirm w = PjConfirm.Notice("It could not be opened.");
        Assert.True(w.IsNotice);
        Assert.Equal(Visibility.Collapsed, w.AYes.Visibility);
        Assert.Equal("OK", w.ANo.Content);
        Assert.True(w.ANo.IsDefault && w.ANo.IsCancel);
        w.Close();
    });

    [Fact]
    public void TheTextFollowsWindowsTextSizeAndScrollsReachablyWhenTooLong() => Sta.Run(() =>
    {
        double at100 = new PjConfirm("x", "Yes", "No").AText.FontSize;
        using (TextScale.Force(200))
        {
            PjConfirm big = new("x", "Yes", "No");
            Assert.Equal(at100 * 2, big.AText.FontSize, 0.01);
            Assert.Equal(at100 * 2, big.AYes.FontSize, 0.01);
            big.Close();
        }
        PjConfirm w = new(string.Join(" ", Enumerable.Repeat("A very long sentence that goes on.", 200)), "Yes", "No");
        w.MaxHeight = 300;
        Looks.ShowOutOfSight(w);
        Assert.True(w.AScroll.ScrollableHeight > 0);
        Assert.True(w.AScroll.IsTabStop);                         // the keyboard can scroll it
        w.Close();
    });

    [Fact]
    public void NoWindowsMessageBoxIsLeftInPuddleJumper()
    {
        string dir = Repo.File("src/PuddleJumper.App");
        foreach (string file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("MessageBox", File.ReadAllText(file), StringComparison.Ordinal);   // Windows' box ignores Text size
        }
    }
}
