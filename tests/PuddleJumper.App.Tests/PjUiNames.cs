// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
extern alias setup;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Setup;
using Sgc.Shell;
using PjSetup = setup::PuddleJumper.Setup;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The names Puddle Jumper really shows a person on a button, a window title, a heading, a switch or a tray menu entry, collected from the program itself with no window shown:
/// the XAML attributes of its windows and of the shared windows, the constants and records the code sets button text from (<c>SupportReportFile.ButtonLabel</c>,
/// <c>ConfirmCopy</c>, <c>UpdatedWhileOpen.Button</c>, <c>SetupNotice</c> and the others), the tray menu's entries and the main window's one action.
/// A document that tells a person to press a button is held to this set by <see cref="UiNameScan"/> (a document once named a button that does not exist).
/// </summary>
internal static class PjUiNames
{
    private static readonly Regex XamlAttribute = new(@"\b(Text|Content|Header|Title|AutomationProperties\.Name)=""([^""]*)""", RegexOptions.CultureInvariant);

    private static readonly HashSet<string> PressedElements = new(StringComparer.Ordinal) { "Button", "CheckBox", "RadioButton", "ToggleButton", "MenuItem", "Hyperlink", "Expander", "Disclosure" };

    // after the fields Collect reads: static fields are set in the order they are written
    private static readonly (HashSet<string> All, HashSet<string> Buttons) Sets = Collect();

    /// <summary>Every real name, in the form <see cref="UiNameScan.Key"/> gives (no trailing ellipsis, no quotes): buttons, switches, menu entries, headings, window titles.</summary>
    internal static IReadOnlySet<string> Real => Sets.All;

    /// <summary>
    /// Only what a person presses or ticks, in the same form: the buttons, switches and disclosure headers of the XAML (<c>Button</c>, <c>CheckBox</c>, <c>RadioButton</c>, <c>ToggleButton</c>,
    /// <c>MenuItem</c>, <c>Hyperlink</c> by their <c>Content</c> or <c>Header</c>, and <c>Expander</c> and <c>Disclosure</c> by its <c>Header</c>), what the code sets a button's text to, and the tray menu's entries.
    /// A document that says "press X" or "the button X" is held to this set; a heading, a window title or a sentence the app says is not in it.
    /// </summary>
    internal static IReadOnlySet<string> Buttons => Sets.Buttons;

    /// <summary>Words Windows, not this app, puts on screen where a document tells a person what to press: not checked against the app.</summary>
    internal static readonly IReadOnlySet<string> WindowsOwned = new HashSet<string>(StringComparer.Ordinal) { "More info", "Run anyway", "Uninstall" };

    private static (HashSet<string> All, HashSet<string> Buttons) Collect()
    {
        HashSet<string> names = new(StringComparer.Ordinal);
        HashSet<string> buttons = new(StringComparer.Ordinal);
        void Add(string? name, bool pressed = false)
        {
            string key = UiNameScan.Key(name ?? string.Empty);
            if (key.Length == 0) { return; }
            _ = names.Add(key);
            if (pressed) { _ = buttons.Add(key); }
        }

        // the windows' XAML (comments are not attributes; a binding is not a name)
        foreach (string folder in new[] { Repo.Src("PuddleJumper.App"), Repo.Src("Sgc.Shell") })
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.xaml", SearchOption.AllDirectories))
            {
                string xaml = Regex.Replace(File.ReadAllText(file), "<!--.*?-->", string.Empty, RegexOptions.Singleline | RegexOptions.CultureInvariant);
                foreach (Match m in XamlAttribute.Matches(xaml))
                {
                    if (!m.Groups[2].Value.Contains('{', StringComparison.Ordinal)) { Add(m.Groups[2].Value); }
                }
                // what a person presses: the Content or Header of the controls that are pressed (the file is XML)
                foreach (XElement element in XDocument.Parse(xaml).Descendants().Where(e => PressedElements.Contains(e.Name.LocalName)))
                {
                    string? label = (string?)element.Attribute("Content") ?? (string?)element.Attribute("Header");
                    if (label is not null && !label.Contains('{', StringComparison.Ordinal)) { Add(label, pressed: true); }
                }
            }
        }

        // the link, the tick boxes and the privacy link under the setup window's Options are words the code gives the family's window
        SetupOptions options = PjSetup.SetupWording.Facts.Options!;
        Add(options.Button, pressed: true);
        Add(options.PrivacyLabel, pressed: true);
        foreach (SetupChoice choice in options.Choices) { Add(choice.Label, pressed: true); }
        foreach (SetupAddition addition in options.Additions) { Add(addition.Label, pressed: true); }

        // what the code sets a button's text to
        Add(SupportReportFile.ButtonLabel, pressed: true);
        Add(ConfirmWindow.CloseLabel, pressed: true);
        Add(AppUninstall.OpenInstalledAppsLabel, pressed: true);
        Add(UpdatedWhileOpen.Button, pressed: true);
        Add(MainWindow.OpenSecurityLabel, pressed: true);
        Add(MainWindow.CheckAgainLabel, pressed: true);
        Add(MainWindow.RemoveLeftoverLabel, pressed: true);
        Add(MainWindow.RemoveSharingLabel, pressed: true);
        Add(MainWindow.StartNowLabel, pressed: true);   // the main window's Start sharing, while Windows is about to start it anyway
        Add(TrayModel.Close, pressed: true);   // the tray's Close, which says so while sharing is on
        Add(TrayModel.CloseWhileSharing, pressed: true);
        Add(TrayModel.PauseAndClose, pressed: true);   // the tray's other Close, beside it while sharing is on
        Add(SetupNotice.Heading);   // a heading, not a button
        Add(SetupNotice.ExactlyHeader, pressed: true);   // the header of a disclosure a person opens
        Add(AppUninstall.YesLabel, pressed: true);
        Add(AppUninstall.NoLabel, pressed: true);
        Add(ConfirmWords.KeepWhatIsThere, pressed: true);
        Add(ConfirmWords.TorYes, pressed: true);
        Add(ConfirmWords.TorNo, pressed: true);
        foreach (ConfirmCopy copy in ConfirmCopies.All.Concat(OtherConfirmCopies()))
        {
            // (the question a confirmation asks is a sentence, not a name: it is not collected)
            Add(copy.Yes, pressed: true);
            Add(copy.No, pressed: true);
        }
        foreach (GeoIpState state in Enum.GetValues<GeoIpState>())
        {
            Add(new GeoIpReport(state, new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc), true).ButtonText, pressed: true);
        }
        Add(SettingsWindow.CheckAgain, pressed: true);   // the same button, when the window could not look
        foreach (ElevatedFixKind kind in Enum.GetValues<ElevatedFixKind>()) { Add((kind == ElevatedFixKind.OpenFirewallSettings ? ElevatedFix.FirewallSettings : new ElevatedFix(kind, "x")).ButtonText, pressed: true); }

        // the tray menu's entries and the main window's one action are literals in a switch: read from the source, and the test checks that they were found
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(Repo.Src("PuddleJumper.Core"), "TrayModel.cs")), @"new\(""([^""]+)"", TrayCommand\.", RegexOptions.CultureInvariant)) { Add(m.Groups[1].Value, pressed: true); }
        // (the action's Content is the button's text; the SetName switch next to it is what a screen reader says for the button, and the HelpText one is a sentence: neither is the button's text)
        string main = File.ReadAllText(Path.Combine(Repo.Src("PuddleJumper.App"), "MainWindow.xaml.cs"));
        foreach (Match m in Regex.Matches(SwitchBody(main, "AAction.Content = _action switch"), @"(?:ControlAction\.\w+|_) => ""([^""]+)""", RegexOptions.CultureInvariant)) { Add(m.Groups[1].Value, pressed: true); }
        foreach (Match m in Regex.Matches(SwitchBody(main, "AutomationProperties.SetName(AAction, _action switch"), @"(?:ControlAction\.\w+|_) => ""([^""]+)""", RegexOptions.CultureInvariant)) { Add(m.Groups[1].Value); }
        return (names, buttons);
    }

    /// <summary>The text of a <c>switch</c> expression that starts with the given text, up to its closing <c>}</c> (these switches hold no braces of their own); empty text fails the test that the names were found.</summary>
    private static string SwitchBody(string source, string start)
    {
        int at = source.IndexOf(start, StringComparison.Ordinal);
        if (at < 0) { return string.Empty; }
        int end = source.IndexOf('}', at);
        return end < 0 ? string.Empty : source[at..end];
    }

    /// <summary>Confirmations the real call sites build with an argument, so <c>ConfirmCopies.All</c> (one per call site) may not hold each of their words.</summary>
    private static IEnumerable<ConfirmCopy> OtherConfirmCopies() =>
    [
        ConfirmWords.RemoveSharing,
        ConfirmWords.RemoveApp(UninstallKind.Package),
        ConfirmWords.RemoveApp(UninstallKind.InstalledAppsPage),
        ConfirmWords.RemoveSharingFor(false),
        ConfirmWords.RemoveApp(UninstallKind.Package, helping: false),
        ConfirmWords.RemoveApp(UninstallKind.InstalledAppsPage, helping: false),
        ConfirmWords.RemoveOthersSharingFor(false),
        ConfirmWords.DeleteLogs("Keep the logs"),
        ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, savesOthers: true),
        ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true),
        ConfirmWords.UpdateSharing,
        ConfirmWords.FinishUpdate,
        ConfirmWords.PutBackSharing,
        ConfirmWords.RemoveLeftover,
        ConfirmWords.RemoveOthersSharing,
        ConfirmWords.OpenNewVersion,
        ConfirmWords.CloseUnsaved,
        ConfirmWords.UpdateCountries("Update the list of countries"),
        ConfirmWords.UpdateCountries("Add the list of countries"),
        ConfirmWords.SaveDisconnects("x", "Do not save"),
    ];
}
