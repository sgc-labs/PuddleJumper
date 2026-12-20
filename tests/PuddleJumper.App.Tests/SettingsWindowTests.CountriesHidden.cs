// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

// The Countries card is hidden in Settings (#249): its code, its button and its confirm stay, and these tests look at the window as it is shipped.
public sealed partial class SettingsWindowTests
{
    /// <summary>Builds a window as the app does: with the Countries card hidden. The tests that look at the card build theirs with it shown (TestInit).</summary>
    internal static SettingsWindow ShippedWindow(Func<SettingsWindow> build)
    {
        bool before = SettingsWindow.ShowCountriesCard;
        SettingsWindow.ShowCountriesCard = false;
        try { return build(); }
        finally { SettingsWindow.ShowCountriesCard = before; }
    }

    [Fact]
    public void TheCountriesCardIsHiddenAndTheRestOfSettingsStays() => Sta.Run(() =>
    {
        Probe p = new();
        SettingsWindow w = ShippedWindow(() => Make(p));
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        Assert.Equal(Visibility.Collapsed, w.ACountriesTitle.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ACountriesCard.Visibility);
        Assert.False(w.ACountriesCard.IsVisible);
        Assert.Empty(p.Looked);   // nothing looks at the lists of countries while the card is hidden
        Assert.True(w.ALimitsCard.IsVisible);
        Assert.True(w.ARemove.IsVisible);
        w.Close();
    });

    [Fact]
    public void NoVisibleWordOfSettingsMentionsCountries() => Sta.Run(() =>
    {
        SettingsWindow w = ShippedWindow(() => Make(new Probe()));
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        List<string> said = [];
        foreach (FrameworkElement e in Looks.Walk(w).OfType<FrameworkElement>().Where(e => e.IsVisible))
        {
            if (e is TextBlock t) { said.Add(t.Text); }
            if (e is ContentControl { Content: string s }) { said.Add(s); }
            said.Add(AutomationProperties.GetName(e));
            said.Add(AutomationProperties.GetHelpText(e));
        }
        Assert.DoesNotContain(said, s => s.Contains("countr", StringComparison.OrdinalIgnoreCase));
        w.Close();
    });

    [Fact]
    public void TheSharingUpdateDialogsNoLongerSpeakOfTheListOfCountries()
    {
        foreach (ConfirmCopy copy in new[] { ConfirmWords.UpdateSharing, ConfirmWords.ReplaceSharing })
        {
            Assert.DoesNotContain("countries", copy.Line + " " + copy.More, StringComparison.OrdinalIgnoreCase);
        }
    }
}
