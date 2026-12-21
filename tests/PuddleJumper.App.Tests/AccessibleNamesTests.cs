// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A name is a label, not a sentence: a name is the words alone, with no sentence ending (a full stop, a question mark, an exclamation mark) and no ellipsis. What the VM
/// pass of 0.9.8 recorded is that a UI Automation listing of the Settings window (a dump and a tab walk) gave "Remove sharing but keep the app.", "Remove Puddle Jumper." and "Delete logs."
/// with a trailing "."; nothing was heard with a screen reader. The buttons' labels end in "…", so the "." in the listing may well be that character, which was not checked by its
/// code; so this keeps to the safe rule and does not claim how any speech engine says either. This walks every window the app builds, in each state it has, through the automation
/// peers a screen reader is given, and fails for any name that ends in one of them. A pass with Narrator or NVDA is still to be made.
/// </summary>
public sealed class AccessibleNamesTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static readonly string[] Endings = [".", "!", "?", "…", "..."];

    private static SnowflakeReading Reading(ProxyState state, string nat = "open", int people = 0, bool brokerOk = true) => new()
    {
        State = state,
        ClientsNow = people,
        NatType = nat,
        BrokerOk = brokerOk,
        BridgeOk = true,
        Version = "0.9.0",
        DayConnections = 5,
        DayKB = 350,
        PeriodConnections = 41,
        PeriodKB = 4600,
        PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
    };

    private static PjMain MainWith(SnowflakeReading? reading, Action<PjMain>? more = null)
    {
        PjMain w = new();
        if (reading is null) { w.NoteNotInstalled(); }
        w.Apply(reading, DateTimeOffset.Now);
        w.ALearn.IsExpanded = true;
        more?.Invoke(w);
        return w;
    }

    private static PjSettings Settings(Action<PjSettings>? more = null)
    {
        PjSettings w = new(Now, 0);
        more?.Invoke(w);
        return w;
    }

    /// <summary>Every window the app builds, in every state it has: the name of the window with how it was made, and what makes it.</summary>
    private static IEnumerable<(string Name, Func<Window> Make)> Windows()
    {
        yield return ("main, not set up", () => MainWith(null));
        yield return ("main, ready", () => MainWith(Reading(ProxyState.Running)));
        yield return ("main, helping", () => MainWith(Reading(ProxyState.Running, people: 3)));
        yield return ("main, stricter network", () => MainWith(Reading(ProxyState.Running, nat: "moderate")));
        yield return ("main, past months", () => MainWith(Reading(ProxyState.Running) with { PastMonths = [new PastMonth(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 350, 12)] }, w =>
        {
            w.APast.IsExpanded = true;
            w.APastCopy.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));   // and what it says when it has copied
        }));
        yield return ("main, paused", () => MainWith(Reading(ProxyState.PausedByUser)));
        yield return ("main, warning", () => MainWith(Reading(ProxyState.Running, brokerOk: false)));
        yield return ("main, problem", () => MainWith(Reading(ProxyState.Error)));
        yield return ("settings", () => Settings());
        yield return ("settings, with the app removal and an update offered", () => Settings(w =>
        {
            w.UninstallPlan = new AppUninstallPlan(UninstallKind.Package, null);
            _ = SettingsScenes.Answer(w, SharingProgramState.UpdateReady);
        }));
        yield return ("settings, the app replaced while open", () => Settings(w =>
        {
            w.UninstallPlan = new AppUninstallPlan(UninstallKind.Package, null);
            _ = SettingsScenes.Answer(w, SharingProgramState.UpdateReady, replaced: true);
        }));
        yield return ("settings, every note open", () => Settings(w =>
        {
            foreach (System.Windows.Controls.Primitives.ToggleButton glyph in Looks.Walk(w).OfType<System.Windows.Controls.Primitives.ToggleButton>()) { glyph.IsChecked = true; }
        }));
        yield return ("settings, metered connection not known", () => Settings(w => w.ShowCost(ConnectionCost.Unknown)));
        yield return ("settings, with a problem", () => Settings(w => w.Say(SettingsScenes.ProblemSaid, isProblem: true)));
        yield return ("settings, with a note", () => Settings(w => w.Say(PjSettings.SharingUpdated, isProblem: false)));
        yield return ("about", () => new PjAbout(_ => null, Path.GetTempPath(), () => true));
        yield return ("about, with a problem", () =>
        {
            PjAbout w = new(_ => throw new System.ComponentModel.Win32Exception("no"), Path.GetTempPath(), () => true);
            w.OnSource(w, new RoutedEventArgs());
            return w;
        });
        yield return ("setup notice", () => new SetupNoticeWindow());
        yield return ("progress, working", () => new ProgressWindow("Puddle Jumper"));
        yield return ("progress, done", () =>
        {
            ProgressWindow w = new("Puddle Jumper");
            w.End(new ElevatedResult(true, null, Undone: false));
            return w;
        });
        yield return ("progress, did not finish", () =>
        {
            ProgressWindow w = new("Puddle Jumper");
            w.End(new ElevatedResult(false, "It could not finish, so nothing was changed.", Undone: true));
            return w;
        });
        foreach ((string name, ConfirmCopy copy) in Questions()) { yield return ("confirm: " + name, () => new ConfirmWindow(PuddleJumper.App.MainWindow.AppName, copy)); }
        yield return ("confirm: a notice", () => ConfirmWindow.Notice(PuddleJumper.App.MainWindow.AppName, "Nothing was changed."));
    }

    /// <summary>Every question the app asks (each <see cref="ConfirmCopy"/>), with both ways the buttons can be worded where the code has two.</summary>
    private static IEnumerable<(string Name, ConfirmCopy Copy)> Questions()
    {
        yield return ("remove sharing", ConfirmWords.RemoveSharing);
        foreach (UninstallKind kind in Enum.GetValues<UninstallKind>()) { yield return ("remove the app, " + kind, ConfirmWords.RemoveApp(kind)); }
        yield return ("remove sharing, helping nobody", ConfirmWords.RemoveSharingFor(false));
        foreach (UninstallKind kind in Enum.GetValues<UninstallKind>()) { yield return ("remove the app, helping nobody, " + kind, ConfirmWords.RemoveApp(kind, helping: false)); }
        yield return ("remove another account's sharing, helping nobody", ConfirmWords.RemoveOthersSharingFor(false));
        yield return ("delete logs, keep", ConfirmWords.DeleteLogs("Keep the logs"));
        yield return ("delete logs, turning logs off", ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, savesOthers: true));
        yield return ("delete logs, save with logs turned off", ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true));
        yield return ("update sharing", ConfirmWords.UpdateSharing);
        yield return ("finish updating", ConfirmWords.FinishUpdate);
        yield return ("put back the program", ConfirmWords.PutBackSharing);
        yield return ("remove what is left", ConfirmWords.RemoveLeftover);
        yield return ("remove another account's sharing", ConfirmWords.RemoveOthersSharing);
        yield return ("open the new version", ConfirmWords.OpenNewVersion);
        yield return ("close without saving", ConfirmWords.CloseUnsaved);
        yield return ("update the list of countries", ConfirmWords.UpdateCountries("Update the list of countries"));
        yield return ("add the list of countries", ConfirmWords.UpdateCountries("Add the list of countries"));
        yield return ("save the change", ConfirmWords.SaveDisconnects("Lowering how many people can use it at once moves anyone using it now to another volunteer's computer. It is saved when you press Save.", "Do not save"));
    }

    private static void Collect(string window, AutomationPeer? peer, string path, List<string> bad, ref int seen)
    {
        if (peer is null) { return; }
        string name = peer.GetName();
        AutomationControlType type = peer.GetAutomationControlType();
        seen++;
        string here = path + "/" + type + " \"" + name + "\"";
        if (Endings.Any(e => name.TrimEnd().EndsWith(e, StringComparison.Ordinal)) && !IsText(peer)) { bad.Add(window + ": " + here); }
        foreach (AutomationPeer child in peer.GetChildren() ?? []) { Collect(window, child, here, bad, ref seen); }
    }

    /// <summary>The words themselves (a line of text, which keeps its own punctuation: it is read as it is written, not as a label).</summary>
    private static bool IsText(AutomationPeer peer) => peer.GetAutomationControlType() == AutomationControlType.Text;

    [Fact]
    public void NoAccessibleNameEndsLikeASentence() => Sta.Run(() =>
    {
        List<string> bad = [];
        int seen = 0;
        foreach ((string name, Func<Window> make) in Windows())
        {
            Window w = make();
            Looks.ShowOutOfSight(w);
            Collect(name, UIElementAutomationPeer.CreatePeerForElement(w), string.Empty, bad, ref seen);
            w.Close();
        }
        Assert.True(seen > 300, "only " + seen + " elements were walked: the windows were not built");
        Assert.True(bad.Count == 0, "names that end like a sentence:\n" + string.Join("\n", bad));
    });
}
