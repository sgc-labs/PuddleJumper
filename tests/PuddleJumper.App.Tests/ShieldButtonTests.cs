// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The UAC shield on the buttons whose action always ends in Windows' permission prompt (sgc-labs/sgc-shared#179, DESIGN_SYSTEM.md section 5, "Buttons that ask Windows for
/// permission"): the "yes" of each removal and update question, Set up on the consent window, and the main window's Start sharing when it switches sharing on again. Not a button
/// that opens a question first (its question's "yes" wears it), not one that asks only sometimes, and never a way out.
/// </summary>
[Trait("Screen", "Size")]
public sealed class ShieldButtonTests
{
    private static readonly bool ShieldAvailable = UacShield.Picture is not null;

    private const string Asks = "Windows asks for your permission";

    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 9, 5, 7, TimeSpan.Zero);

    private static SnowflakeReading Reading(ProxyState state) => new()
    {
        State = state,
        ClientsNow = 3,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
    };

    public static TheoryData<string, ConfirmCopy, bool> Questions() => new()
    {
        { "RemoveSharing", ConfirmWords.RemoveSharing, true },
        { "RemoveLeftover", ConfirmWords.RemoveLeftover, true },
        { "RemoveOthersSharing", ConfirmWords.RemoveOthersSharing, true },
        { "RemoveApp (package)", ConfirmWords.RemoveApp(UninstallKind.Package), true },
        { "RemoveApp (installed apps)", ConfirmWords.RemoveApp(UninstallKind.InstalledAppsPage), true },
        { "RemoveSharing (helping nobody)", ConfirmWords.RemoveSharingFor(false), true },
        { "RemoveOthersSharing (helping nobody)", ConfirmWords.RemoveOthersSharingFor(false), true },
        { "RemoveApp (package, helping nobody)", ConfirmWords.RemoveApp(UninstallKind.Package, helping: false), true },
        { "DeleteLogs", ConfirmWords.DeleteLogs(ConfirmWords.KeepThem), true },
        { "UpdateSharing", ConfirmWords.UpdateSharing, true },
        { "ReplaceSharing", ConfirmWords.ReplaceSharing, true },
        { "PutBackSharing", ConfirmWords.PutBackSharing, true },
        { "FinishUpdate", ConfirmWords.FinishUpdate, true },
        { "Add countries", ConfirmWords.UpdateCountries("Add the list of countries"), true },
        { "Update countries", ConfirmWords.UpdateCountries("Update the list of countries"), true },
        { "CloseUnsaved", ConfirmWords.CloseUnsaved, false },
        { "OpenNewVersion", ConfirmWords.OpenNewVersion, false },
        { "SaveDisconnects", ConfirmWords.SaveDisconnects("Fewer people can be helped at once.", "Do not save"), true },
        { "TorOnThisPc", ConfirmWords.TorOnThisPc(TorOnPc.UnreadableWarning), false },
        { "TorOnThisPc (asked again)", ConfirmWords.TorOnThisPc(TorOnPc.BridgeWarning, asksForPermission: true), true },
    };

    [Theory]
    [MemberData(nameof(Questions))]
    public void AQuestionsYesWearsTheShieldExactlyWhenGoingAheadAlwaysAsksWindows(string name, ConfirmCopy copy, bool asks)
    {
        Assert.True(asks == copy.AsksForPermission, $"{name}: shield expected {asks}");
        // The question and the shield agree: a question says "Windows asks for your permission" exactly where its yes wears the shield.
        Assert.True(asks == (copy.Line + " " + copy.More).Contains(Asks, StringComparison.Ordinal), $"{name}: what it says about permission and its shield differ");
    }

    [Fact]
    public void TheYesOfEachQuestionThatAsksWearsTheShieldAndTheWayOutNeverDoes() => Sta.Run(() =>
    {
        foreach ((string name, ConfirmCopy copy, bool asks) in Questions().Select(row => ((string)row[0], (ConfirmCopy)row[1], (bool)row[2])))
        {
            ConfirmWindow w = new("Puddle Jumper", copy);
            Looks.ShowOutOfSight(w);
            try
            {
                Assert.True((asks && ShieldAvailable) == (w.AYes.ContentTemplate is not null), name);
                Assert.Null(w.ANo.ContentTemplate);
                Assert.Equal(copy.Yes, UIElementAutomationPeer.CreatePeerForElement(w.AYes).GetName());   // the label is still the name a screen reader says
            }
            finally { w.Close(); }
        }
    });

    [Fact]
    public void OnlyStartSharingThatSwitchesSharingOnWearsTheShieldInTheMainWindow() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjWindow w = new();
        Looks.ShowOutOfSight(w);
        try
        {
            foreach (ProxyState state in Enum.GetValues<ProxyState>())
            {
                w.Apply(Reading(state), Taken);
                ControlAction action = SnowflakeServiceControl.ActionFor(Reading(state));
                if (action == ControlAction.None) { continue; }
                bool wears = action == ControlAction.SwitchOn && ShieldAvailable;
                Assert.True(wears == (w.AAction.ContentTemplate is not null), $"{state} ({action}) shield expected {wears}");
            }
            w.Apply(Reading(ProxyState.Off), Taken);
            Assert.Equal("Start sharing", w.AAction.Content);   // the label stays the button's content
            Assert.Equal("Start sharing", UIElementAutomationPeer.CreatePeerForElement(w.AAction).GetName());
            w.Apply(Reading(ProxyState.Running), Taken);
            Assert.Null(w.AAction.ContentTemplate);              // the shield goes when the action changes
            w.NoteNotInstalled();
            w.Apply(null, Taken);
            Assert.Null(w.AAction.ContentTemplate);              // Set up opens the consent window first: its button wears the shield
        }
        finally { w.Close(); }
    });

    [Fact]
    public void SetUpOnTheConsentWindowWearsTheShieldAndCancelDoesNot() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        try
        {
            Assert.Equal(ShieldAvailable, w.ASetUp.ContentTemplate is not null);
            Assert.Null(w.ACancel.ContentTemplate);
            Assert.Equal("Start sharing", UIElementAutomationPeer.CreatePeerForElement(w.ASetUp).GetName());
        }
        finally { w.Close(); }
    });

    [Fact]
    public void NoOtherMainWindowOrSettingsButtonWearsAShield() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjWindow main = new();
        SettingsWindow settings = new(new SnowflakeSettings(7, 1234, 0, 1, false, true), 0);
        Looks.ShowOutOfSight(main);
        Looks.ShowOutOfSight(settings);
        try
        {
            main.Apply(Reading(ProxyState.Running), Taken);
            foreach (Window window in new Window[] { main, settings })
            {
                foreach (Button button in Looks.Walk(window).OfType<Button>().Where(b => !ReferenceEquals(b, main.AAction) || window != main))
                {
                    Assert.True(button.ContentTemplate is null, $"{window.GetType().Name}: {button.Name} wears a shield but opens a question or saves");
                }
            }
        }
        finally { main.Close(); settings.Close(); }
    });
}
