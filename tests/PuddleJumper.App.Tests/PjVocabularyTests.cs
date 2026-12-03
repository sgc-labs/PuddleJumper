// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper is one thing to the person (issue #218): it is what shares, and "the proxy" is never a second thing in any text they read.
/// "Snowflake" is said once, in the sentence that says what the app is (About, the setup notice and the README). Code, comments and the
/// developer documents keep their own words; these tests read only what a person reads.
/// </summary>
public sealed class PjVocabularyTests
{
    /// <summary>Every attribute of a window's XAML that a person or a screen reader reads (comments are not attributes).</summary>
    private static IEnumerable<(string File, string Value)> XamlTexts()
    {
        Regex attribute = new(@"\b(Text|Content|Title|ToolTip|AutomationProperties\.Name|AutomationProperties\.HelpText)=""([^""]*)""", RegexOptions.CultureInvariant);
        foreach (string file in Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.xaml"))
        {
            string text = Regex.Replace(File.ReadAllText(file), "<!--.*?-->", string.Empty, RegexOptions.Singleline | RegexOptions.CultureInvariant);
            foreach (Match m in attribute.Matches(text)) { yield return (Path.GetFileName(file), m.Groups[2].Value); }
        }
    }

    /// <summary>The sentences the code gives a person, from every place that holds one for the windows, the tray and the progress window.</summary>
    private static IEnumerable<string> Sentences()
    {
        yield return SharingNotice.What;
        yield return SharingNotice.Address;
        yield return SharingNotice.Data;
        yield return PauseNotes.PauseHelp;
        yield return PauseNotes.ContinueHelp;
        foreach (string paragraph in SetupNotice.Paragraphs) { yield return paragraph; }
        yield return SetupNotice.Heading;
        foreach (string line in SetupNotice.Lines) { yield return line; }
        yield return SetupNotice.ExactlyHeader;
        foreach (ConfirmCopy copy in ConfirmCopies.All)
        {
            yield return copy.Question;
            yield return copy.Line;
            yield return copy.More;
            yield return copy.Yes;
            yield return copy.No;
        }
        yield return AppUninstall.PressUninstall;
        yield return AppUninstall.Declined;
        yield return AppUninstall.CouldNotStart;
        yield return AppUninstall.YesLabel;
        yield return AppUninstall.NoLabel;
        foreach (UninstallKind kind in Enum.GetValues<UninstallKind>()) { yield return AppUninstall.Question(new AppUninstallPlan(kind, kind == UninstallKind.Package ? "{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}" : null)); }
        yield return AppShell.ClosedToTrayNote;
        yield return SettingsWindow.RemoveQuestion;
        yield return SettingsWindow.DeleteLogsQuestion;
        yield return SettingsWindow.LogsNoteText;
        yield return SettingsWindow.SpeedNoteText;
        yield return SettingsWindow.CountsNotShown;
        yield return SettingsWindow.PermissionNotGiven;
        yield return SettingsWindow.DeleteLogsAndSaveQuestion;
        yield return SettingsWindow.SpreadWithoutAmount;
        yield return SettingsWindow.SpeedGuideText;
        yield return SettingsWindow.SharingUpdateText;
        yield return SettingsWindow.SharingRepairText;
        yield return SettingsWindow.UpdateSharingQuestion;
        yield return UpdatedWhileOpen.Sentence;
        yield return UpdatedWhileOpen.Button;
        yield return UpdatedWhileOpen.ButtonHelp;
        foreach (ConfirmCopy copy in new[] { ConfirmCopy.UpdateSharing, ConfirmCopy.OpenNewVersion, ConfirmCopy.DeleteLogs("Keep them", savesOthers: true) })
        {
            yield return copy.Question;
            yield return copy.Line;
            yield return copy.More;
        }
        foreach (GeoIpState state in Enum.GetValues<GeoIpState>())
        {
            foreach (bool fixable in new[] { false, true }) { yield return SettingsWindow.CountryReason(new GeoIpReport(state, new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc), fixable)); }
        }
        yield return SettingsWindow.CountryReason(null);
        foreach (TrayCommand command in Enum.GetValues<TrayCommand>()) { yield return ShellTrayIcon.HelpFor(command); }
        foreach (ControlAction action in Enum.GetValues<ControlAction>())
        {
            foreach (TrayMenuItem item in TrayModel.Of(SnowflakeSummary.NotSetUp, action).Menu) { yield return item.Text; }
        }
        foreach (ControlResult result in Enum.GetValues<ControlResult>()) { yield return SnowflakeServiceControl.Sentence(result); }
        foreach (ElevatedWhy why in ElevatedReasons.All) { yield return ElevatedReasons.Say(why); }
        yield return ElevatedLauncher.LostTouch;
        // the main sentence for every state the host can report, and for none
        foreach (ProxyState state in Enum.GetValues<ProxyState>())
        {
            SnowflakeSummary summary = SnowflakeSummary.Of(new SnowflakeReading { State = state, ClientsNow = 2, BrokerOk = true, BridgeOk = true });
            yield return summary.Headline;
            yield return summary.Line;
            yield return summary.More;
        }
        foreach (SnowflakeSummary summary in new[] { SnowflakeSummary.Of(null), SnowflakeSummary.Looking, SnowflakeSummary.StartingUp, SnowflakeSummary.NotStaying, SnowflakeSummary.NotSetUp,
            SnowflakeSummary.Of(new SnowflakeReading { State = ProxyState.Running, BrokerOk = false }),
            SnowflakeSummary.Of(new SnowflakeReading { State = ProxyState.Running, BridgeOk = false }),
            SnowflakeSummary.Of(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 1, BridgeOk = false }),
            SnowflakeSummary.Of(new SnowflakeReading { State = ProxyState.Running, NatType = "strict" }) })
        {
            yield return summary.Headline;
            yield return summary.Line;
            yield return summary.More;
        }
        yield return TorOnPc.Warning([new("T", "tor.exe --defaults-torrc x", null)]) ?? string.Empty;
    }

    [Fact]
    public void NoWindowsTextSaysProxy()
    {
        foreach ((string file, string value) in XamlTexts())
        {
            Assert.False(value.Contains("proxy", StringComparison.OrdinalIgnoreCase), $"{file}: \"{value}\"");
        }
    }

    [Fact]
    public void NoSentenceTheCodeGivesAPersonSaysProxy()
    {
        int checkedCount = 0;
        foreach (string sentence in Sentences())
        {
            Assert.False(sentence.Contains("proxy", StringComparison.OrdinalIgnoreCase), sentence);
            checkedCount++;
        }
        Assert.True(checkedCount > 60, "the list of sentences is not the list it was meant to be");
    }

    [Fact]
    public void SnowflakeIsSaidOnlyWhereTheAppSaysWhatItIs()
    {
        // allowed: the one sentence (and the data sentence that names the Tor Project's server) in About and the setup notice; nowhere in a window's own controls
        foreach ((string file, string value) in XamlTexts())
        {
            Assert.False(value.Contains("Snowflake", StringComparison.OrdinalIgnoreCase), $"{file}: \"{value}\"");
        }
        string[] allowed = [SharingNotice.What, SharingNotice.Data, SharingNotice.Both, SetupNotice.What, .. SetupNotice.Paragraphs];
        foreach (string sentence in Sentences())
        {
            if (sentence.Contains("Snowflake", StringComparison.OrdinalIgnoreCase)) { Assert.Contains(sentence, allowed); }
        }
        Assert.Contains("Snowflake", SharingNotice.What, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAboutWindowAndTheSetupNoticeSayWhatTheAppIsInTheSameWords()
    {
        Assert.Equal("Puddle Jumper lets you help people in countries that block the open internet. While it is running, they can connect to the Tor network through your PC. It uses Tor's Snowflake technology, and is not made by the Tor Project.", SharingNotice.What);
        Assert.Equal(SharingNotice.What, SetupNotice.What);
        Assert.Equal("Set up Puddle Jumper?", SetupNotice.Heading);
    }

    [Fact]
    public void TheRemovalButtonsAreNamedAsTheAppAndTheInstallerSayThem()
    {
        string settings = File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml"));
        int keep = settings.IndexOf("Content=\"Remove sharing but keep the app…\"", StringComparison.Ordinal);
        int all = settings.IndexOf("Content=\"Remove Puddle Jumper…\"", StringComparison.Ordinal);
        Assert.True(keep > 0 && all > keep, "the removal that keeps the app comes first, the one that goes furthest last (the design's order)");
        Assert.Contains("x:Name=\"ARemove\"", settings[..keep], StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ARemoveAll\"", settings[keep..all], StringComparison.Ordinal);
        Assert.Contains("Brand.Style.Button.QuietDanger", settings[..all], StringComparison.Ordinal);
    }
}
