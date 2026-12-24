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
/// permission"): the "yes" of each such question, and the main window's Start sharing where something has to be put right first. Not a button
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
        { "RemoveApp", ConfirmWords.RemoveApp(), true },
        { "RemoveApp (helping nobody)", ConfirmWords.RemoveApp(helping: false), true },
        { "DeleteLogs", ConfirmWords.DeleteLogs(ConfirmWords.KeepThem), true },
        { "Add countries", ConfirmWords.UpdateCountries("Add the list of countries"), true },
        { "Update countries", ConfirmWords.UpdateCountries("Update the list of countries"), true },
        { "CloseUnsaved", ConfirmWords.CloseUnsaved, false },
        { "OpenNewVersion", ConfirmWords.OpenNewVersion, false },
        { "SaveDisconnects", ConfirmWords.SaveDisconnects("Fewer people can be helped at once.", "Do not save"), true },
        { "TorOnThisPc", ConfirmWords.TorOnThisPc(TorOnPc.UnreadableWarning), false },
        { "TorOnThisPc (something has to be put right first)", ConfirmWords.TorOnThisPc(TorOnPc.BridgeWarning, asksForPermission: true), true },
    };

    [Theory]
    [MemberData(nameof(Questions))]
    public void AQuestionsYesWearsTheShieldExactlyWhenGoingAheadAlwaysAsksWindows(string name, ConfirmCopy copy, bool asks)
    {
        Assert.True(asks == copy.AsksForPermission, $"{name}: shield expected {asks}");
        // the shield says it to the eye, and the button's own hint to a screen reader (the test below): the question does not say it again
        Assert.DoesNotContain(Asks, copy.Line + " " + copy.More, StringComparison.Ordinal);
    }

    /// <summary>Whether the shield is drawn in the button: every "yes" has a template of its own, for its access key.</summary>
    private static bool Wears(System.Windows.Media.Visual node) => node is UacShieldMark
        || Enumerable.Range(0, System.Windows.Media.VisualTreeHelper.GetChildrenCount(node)).Any(i => System.Windows.Media.VisualTreeHelper.GetChild(node, i) is System.Windows.Media.Visual child && Wears(child));

    [Fact]
    public void TheYesOfEachQuestionThatAsksWearsTheShieldAndTheWayOutNeverDoes() => Sta.Run(() =>
    {
        static bool Wears(System.Windows.Controls.Button button) => Design.DrawnTree.Below(button).OfType<UacShieldMark>().Any();   // what is drawn: a label with an access key has a template too
        foreach ((string name, ConfirmCopy copy, bool asks) in Questions().Select(row => ((string)row[0], (ConfirmCopy)row[1], (bool)row[2])))
        {
            ConfirmWindow w = new("Puddle Jumper", copy);
            Looks.ShowOutOfSight(w);
            try
            {
                Assert.True((asks && ShieldAvailable) == Wears(w.AYes), name);
                Assert.False(Wears(w.ANo), name);
                Assert.True(asks == System.Windows.Automation.AutomationProperties.GetHelpText(w.AYes).Contains(Asks, StringComparison.Ordinal), $"{name}: what the button says of permission and its shield differ");
                Assert.Equal(copy.Yes, UIElementAutomationPeer.CreatePeerForElement(w.AYes).GetName());   // the label is still the name a screen reader says
            }
            finally { w.Close(); }
        }
    });

    [Fact]
    public void OnlyStartSharingThatPutsSharingRightWearsTheShieldInTheMainWindow() => Sta.Run(() =>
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
                bool wears = action == ControlAction.PutRight && ShieldAvailable;
                Assert.True(wears == (w.AAction.ContentTemplate is not null), $"{state} ({action}) shield expected {wears}");
            }
            w.Apply(Reading(ProxyState.Off), Taken);
            Assert.Equal("Start sharing", w.AAction.Content);   // the label stays the button's content
            Assert.Equal("Start sharing", UIElementAutomationPeer.CreatePeerForElement(w.AAction).GetName());
            w.Apply(Reading(ProxyState.Running), Taken);
            Assert.Null(w.AAction.ContentTemplate);              // the shield goes when the action changes
            w.NoteNotInstalled();
            w.Apply(null, Taken);
            Assert.Equal(ShieldAvailable, w.AAction.ContentTemplate is not null);   // sharing that is not there is put there behind Windows' prompt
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
