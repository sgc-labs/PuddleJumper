// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation.Peers;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What a person is told before their first Start sharing. There is no question window: the main window says it beside the button, so every fact a person might refuse over
/// is on show or one press away behind Learn more, and a screen reader is given it with the state.
/// </summary>
public sealed class FirstStartWordsTests
{
    private static readonly string[] Jargon = ["proxy", "service", "broker", "relay", "Snowflake", "Stargate"];

    private static PjWindow ReadyToStart()
    {
        Sta.UseDispatcherContext();
        PjWindow w = new(new ProxyStatus { HasShared = () => false });
        Looks.ShowOutOfSight(w);
        w.ApplyView(new ProxyView(null, SnowflakeSummary.ReadyToStart, ControlAction.Start, DateTimeOffset.Now));
        Looks.Settle(w);
        return w;
    }

    [Fact]
    public void WhoConnectsAndWhatTheySeeIsOnShowBesideTheButton() => Sta.Run(() =>
    {
        PjWindow w = ReadyToStart();
        Assert.Equal("Ready to start", w.AHero.Headline);
        Assert.Contains("People whose internet is censored will connect through this PC.", w.AHero.Line, StringComparison.Ordinal);   // who connects
        Assert.Contains("They can see its internet address.", w.AHero.Line, StringComparison.Ordinal);                                  // and what they see
        Assert.True(w.AAction.IsVisible);
        Assert.Equal("Start sharing", w.AAction.Content);
        string heard = UIElementAutomationPeer.CreatePeerForElement(w.AHero.Statement!).GetName();
        Assert.Contains(SnowflakeSummary.FirstStartLine, heard, StringComparison.Ordinal);   // a screen reader is told it with the state, before it comes to the button
        w.Close();
    });

    [Fact]
    public void LearnMoreHoldsEveryOtherFactWorthRefusing() => Sta.Run(() =>
    {
        PjWindow w = ReadyToStart();
        Assert.NotEmpty(w.AHero.About);
        Assert.False(w.AHero.IsOpen);
        string more = w.AHero.Details;
        Assert.Contains("Tor Project's servers see the address too", more, StringComparison.Ordinal);   // who else learns the address
        Assert.Contains("Google", more, StringComparison.Ordinal);
        Assert.Contains("BlackBerry, which tell this PC its address", more, StringComparison.Ordinal);   // and why
        Assert.Contains("What people send is encrypted", more, StringComparison.Ordinal);   // that it passes through
        Assert.Contains("Puddle Jumper cannot read it", more, StringComparison.Ordinal);
        Assert.Contains("They cannot reach your files.", more, StringComparison.Ordinal);
        Assert.Contains("Sharing carries on after a restart.", more, StringComparison.Ordinal);   // that it starts with Windows
        Assert.Contains("There is no data limit unless one is set in Settings.", more, StringComparison.Ordinal);
        Assert.Contains("Puddle Jumper opens at sign-in, unless that is turned off.", more, StringComparison.Ordinal);
        Assert.Equal(0, SnowflakeSettings.Default(SnowflakePorts.Lowest).CapGB);   // and that is what sharing starts with
        foreach (string word in Jargon)
        {
            Assert.DoesNotContain(word, w.AHero.Line + " " + more, StringComparison.OrdinalIgnoreCase);
        }
        w.Close();
    });

    /// <summary>The figure is of sharing that has not begun: it comes with the first Start, and it is the way to Connections.</summary>
    [Fact]
    public void TheFigureAndTheLitRingComeOnlyOnceSharingHasBegun() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjWindow w = new(new ProxyStatus { HasShared = () => false });
        Looks.ShowOutOfSight(w);
        SnowflakeReading made = new() { State = ProxyState.PausedByUser, BrokerOk = true, BridgeOk = true, Stop = new StopFound(true, null) };   // as the setup program leaves it
        w.Apply(made, DateTimeOffset.Now);
        Assert.Equal(SnowflakeSummary.ReadyToStart.Headline, w.AHero.Headline);
        Assert.False(w.AFigure.IsVisible);
        Assert.Equal(RingState.Off, w.APicture.State);
        w.Apply(made with { State = ProxyState.Running, NatType = "unrestricted", Stop = null }, DateTimeOffset.Now);
        Looks.Settle(w);
        Assert.True(w.AFigure.IsVisible);
        Assert.Equal(RingState.Lit, w.APicture.State);   // sharing, and nobody has come yet
        w.Close();
    });

    /// <summary>That this account has shared is one value among its other choices, which a removal of the app takes away with them; anything else there is no yes.</summary>
    [Fact]
    public void ThatThisAccountHasSharedIsRememberedInItsOwnPartOfTheRegistry()
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            Assert.Equal(0, SharedBefore.Read(user));
            SharedBefore.Remember(user, 2);
            Assert.Equal(2, SharedBefore.Read(user));   // it only stopped sharing
            SharedBefore.Remember(user, 1);
            Assert.Equal(1, SharedBefore.Read(user));
            using RegistryKey key = user.OpenSubKey(SnowflakeOperations.PersonalKeyPath, writable: true)!;
            Assert.Equal(["StartedSharing"], key.GetValueNames());
            Assert.Equal(RegistryValueKind.DWord, key.GetValueKind("StartedSharing"));
            key.SetValue("StartedSharing", "1");
            Assert.Equal(0, SharedBefore.Read(user));
            key.SetValue("StartedSharing", 3, RegistryValueKind.DWord);
            Assert.Equal(0, SharedBefore.Read(user));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void AnAccountThatSharedBeforeIsNotToldItAgain()
    {
        ServiceDetails setupsOwnStop = new(Stop: new StopFound(true));
        foreach (bool shared in new[] { false, true })
        {
            ProxyStatus status = new() { HasShared = () => shared };
            status.NoteDetails(setupsOwnStop);
            status.NotePaused();
            Assert.Equal(shared ? "Stopped" : "Ready to start", status.Show(null, DateTimeOffset.Now).Summary.Headline);
        }
    }
}
