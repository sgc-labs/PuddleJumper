// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper is one thing to the person: it is what shares, and "the proxy" is never a second thing in any text they read.
/// "Snowflake" is said where the app says what it is and whose technology it uses: the setup notice (and the README) and, behind About's small print,
/// the paragraph that says what Snowflake is. The update of the program names it too, and so may the changelog's lines behind About's What's new. Everywhere else the person is told about "sharing". Code, comments and the developer documents keep their
/// own words; these tests read only what a person reads.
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
        yield return AboutWindow.SnowflakeText;
        yield return SharingNotice.Address;
        yield return SharingNotice.Data;
        yield return SwitchNotes.StartHelp;
        yield return SwitchNotes.StopHelp;
        yield return SwitchNotes.PutRightHelp;
        yield return MainWindow.StartNowLabel;
        foreach (ConfirmCopy copy in ConfirmCopies.All)
        {
            yield return copy.Question;
            yield return copy.Line;
            yield return copy.More;
            yield return copy.Yes;
            yield return copy.No;
        }
        foreach (UninstallNotice notice in AppUninstall.AllNotices)
        {
            yield return notice.Statement;
            yield return notice.Text;
        }
        yield return AppUninstall.OpenInstalledAppsLabel;
        yield return AppUninstall.YesLabel;
        yield return AppUninstall.NoLabel;
        yield return PjShell.ClosedToTrayNote;
        yield return SettingsWindow.LogsNoteText;
        yield return SettingsWindow.StandardLogsNoteText;
        yield return SettingsWindow.DeleteLogsNoteText;
        yield return SettingsWindow.SpeedNoteText;
        yield return SettingsWindow.CountsNotShown;
        yield return SettingsWindow.PermissionNotGiven;
        yield return SettingsWindow.SpreadWithoutAmount;
        yield return SettingsWindow.SpeedGuideText;
        yield return PuddleJumper.Core.SnowflakeSummary.AskAnAdministrator;
        yield return SettingsWindow.StandardText;   // what a standard account reads in place of the buttons
        yield return SettingsWindow.StandardSaveHelp;
        foreach (SnowflakeSummary standard in StandardAccountSummaries())
        {
            yield return standard.Headline;
            yield return standard.Line;
            yield return standard.More;
        }
        yield return UpdatedWhileOpen.Sentence;
        yield return UpdatedWhileOpen.Button;
        yield return UpdatedWhileOpen.ButtonHelp;
        foreach (ConfirmCopy copy in new[] { ConfirmWords.OpenNewVersion, ConfirmWords.CloseUnsaved, ConfirmWords.DeleteLogs("Keep the logs", savesOthers: true), ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true) })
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
            foreach (TrayMenuItem item in TrayModel.Of(SnowflakeSummary.NotRunningYet, action).Menu) { yield return item.Text; }
        }
        foreach (ControlResult result in Enum.GetValues<ControlResult>()) { yield return SnowflakeServiceControl.Sentence(result); }
        foreach (ElevatedWhy why in ElevatedReasons.All) { yield return ElevatedReasons.Say(why); }
        yield return ElevatedLauncher.LostTouch;
        yield return ElevatedLauncher.AdministratorProtection;   // #5
        // the main sentence for every state the host can report, and for none
        foreach (ProxyState state in Enum.GetValues<ProxyState>())
        {
            SnowflakeSummary summary = SnowflakeSummary.Of(new SnowflakeReading { State = state, ClientsNow = 2, BrokerOk = true, BridgeOk = true });
            yield return summary.Headline;
            yield return summary.Line;
            yield return summary.More;
        }
        foreach (SnowflakeSummary summary in new[] { SnowflakeSummary.Of(null), SnowflakeSummary.Looking, SnowflakeSummary.StartingUp, SnowflakeSummary.NotStaying, SnowflakeSummary.ReadyToStart, SnowflakeSummary.Stopped(null), SnowflakeSummary.SharingWithoutNumbers, SnowflakeSummary.NeedsPuttingRight, SnowflakeSummary.ProgramMissing, SnowflakeSummary.ProgramAndCopyMissing, SnowflakeSummary.ProgramBlocked, SnowflakeSummary.SwitchedOff, SnowflakeSummary.StartingSoon, SnowflakeSummary.NotAnsweringYet, SnowflakeSummary.NotRunningYet, SnowflakeSummary.OnButSilent,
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
        yield return TorOnPc.CouldNotCheckWarning;
        yield return TorOnPc.FoundAfterAllWarning;
    }

    /// <summary>What the window says to a standard account that is offered no button.</summary>
    private static IEnumerable<SnowflakeSummary> StandardAccountSummaries()
    {
        DateTimeOffset now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
        SnowflakeReading?[] readings = [null, new() { State = ProxyState.Off }, new() { State = ProxyState.Running }, new() { State = ProxyState.PausedByUser }];
        foreach (SnowflakeReading? reading in readings) { yield return new ProxyStatus { AccountCanApprove = false, MayControl = () => false }.Show(reading, now).Summary; }
        foreach (SharingProgramState state in Enum.GetValues<SharingProgramState>())
        {
            ProxyStatus gone = new() { AccountCanApprove = false };
            _ = gone.NoteProgram(state);
            yield return gone.Show(null, now).Summary;
        }
        ProxyStatus absent = new() { AccountCanApprove = false };
        absent.NoteNotInstalled();
        yield return absent.Show(null, now).Summary;
        ProxyStatus ready = new() { AccountCanApprove = false, HasShared = () => false };
        ready.NoteDetails(new ServiceDetails(false, false, false, false, new StopFound(true)));
        ready.NoteStopped(true);
        yield return ready.Show(null, now).Summary;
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

    /// <summary>What names the program itself: gone, blocked or allowed again. "Sharing" stays the word for the state.</summary>
    private static readonly string[] OfTheProgram =
    [
        SnowflakeSummary.ProgramMissing.Headline, SnowflakeSummary.ProgramMissing.More, SnowflakeSummary.ProgramAndCopyMissing.More, SnowflakeServiceControl.Sentence(ControlResult.ProgramMissing),
        SnowflakeSummary.ProgramBlocked.Line, SnowflakeSummary.ProgramBlocked.More, SnowflakeServiceControl.Sentence(ControlResult.ProgramBlocked), MainWindow.OpenSecurityHelp, MainWindow.CheckAgainHelp,
        .. StandardAccountSummaries().Where(s => s.More.Contains("Snowflake", StringComparison.Ordinal)).Select(s => s.More),   // the same things said to a standard account
    ];

    [Fact]
    public void SnowflakeIsNamedOnlyInAllowedSentences()
    {
        // allowed: About (its small print: what Snowflake is, and the data sentence that names the Tor Project's server; the changelog's lines behind What's new), and what is said of the program itself
        foreach ((string file, string value) in XamlTexts())
        {
            if (file is "AboutWindow.xaml" || OfTheProgram.Contains(value)) { continue; }
            Assert.False(value.Contains("Snowflake", StringComparison.OrdinalIgnoreCase), $"{file}: \"{value}\"");
        }
        string[] allowed = [SharingNotice.What, SharingNotice.Data, SharingNotice.Both, AboutWindow.SnowflakeText, .. OfTheProgram];
        foreach (string sentence in Sentences())
        {
            // the speed limit's own name, as Windows shows it, is a name to look for, not the word in a sentence
            string words = sentence.Replace(SnowflakeProxy.SpeedLimitName(SnowflakeProxy.ServiceName), string.Empty, StringComparison.Ordinal);
            if (words.Contains("Snowflake", StringComparison.OrdinalIgnoreCase)) { Assert.Contains(sentence, allowed); }
        }
        Assert.Contains("Snowflake", SharingNotice.What, StringComparison.Ordinal);
        Assert.Contains("Snowflake", AboutWindow.SnowflakeText, StringComparison.Ordinal);
    }

    /// <summary>Everything a person or a screen reader reads in a window, shown or behind a closed disclosure: text, labels, accessible names and help.</summary>
    private static IEnumerable<string> WindowTexts(System.Windows.Window w)
    {
        foreach (System.Windows.DependencyObject d in Looks.Walk(w))
        {
            switch (d)
            {
                case System.Windows.Controls.TextBlock t: yield return t.Text; break;
                case System.Windows.Controls.TextBox b: yield return b.Text; break;
                case System.Windows.Controls.ContentControl { Content: string s }: yield return s; break;
                case Sgc.Shell.Design.StatusHero h: yield return h.Headline; yield return h.Line; break;
            }
            yield return System.Windows.Automation.AutomationProperties.GetName(d);
            yield return System.Windows.Automation.AutomationProperties.GetHelpText(d);
        }
        yield return w.Title;
    }

    [Fact]
    public void NoWindowButAboutSaysSnowflakeAndAboutSaysItOnlyBehindItsClosedParts() => Sta.Run(() =>
    {
        // the update's words may be part of a longer text (a question's accessible name holds its line): what is left once they are taken out must not say it
        static string Rest(string text) => OfTheProgram.OrderByDescending(u => u.Length).Aggregate(text, (t, u) => t.Replace(u, string.Empty, StringComparison.Ordinal));
        System.Windows.Window[] others =
        [
            new MainWindow(),
            new SettingsWindow(new SnowflakeSettings(10, 12345, 0, 1, true, true), 0),
            new ConfirmWindow(PuddleJumper.App.MainWindow.AppName, ConfirmWords.RemoveApp()),
            new Sgc.Shell.ProgressWindow("Puddle Jumper"),
            .. ConfirmCopies.All.Select(copy => (System.Windows.Window)new ConfirmWindow(PuddleJumper.App.MainWindow.AppName, copy)),
        ];
        foreach (System.Windows.Window w in others)
        {
            foreach (string text in WindowTexts(w)) { Assert.False(Rest(text).Contains("Snowflake", StringComparison.OrdinalIgnoreCase), $"{w.GetType().Name}: {text}"); }
            w.Close();
        }
        AboutWindow about = new(_ => null, Path.GetTempPath(), () => true);
        string[] mentions = [.. WindowTexts(about).Where(t => t.Contains("Snowflake", StringComparison.OrdinalIgnoreCase))];
        Assert.Contains(AboutWindow.SnowflakeText, mentions);
        // and the data sentence, which names the Tor Project's server, and the changelog's own lines behind "What's new", when this version added any
        foreach (string text in mentions) { Assert.Contains(text, (string[])[AboutWindow.SnowflakeText, SharingNotice.Both, .. about.Changes]); }
        Assert.DoesNotContain("Snowflake", about.AWhat.Text, StringComparison.Ordinal);   // the one sentence on show says "sharing"
        Assert.False(about.ASmallPrint.IsExpanded || about.ASnowflake.IsVisible);          // closed until the person opens the small print
        Assert.False(about.ANews.IsExpanded || about.ANewsLines.IsVisible);                // and so is what changed
        Assert.DoesNotContain("Snowflake", WhatsNew.Title, StringComparison.Ordinal);
        about.Close();
    });

    [Fact]
    public void AboutSaysWhatTheAppIs()
    {
        Assert.Equal("Puddle Jumper lets you help people in countries that censor the internet. They can connect to the Tor network through your PC. It uses Snowflake, the program from Tor that does the sharing, and is not made by the Tor Project. Tor is a network, run by volunteers, that keeps the sites people visit from learning where they are.", SharingNotice.What);
    }

    [Fact]
    public void TheOneRemovalIsNamedAndQuiet()
    {
        string settings = File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml"));
        int all = settings.IndexOf("Content=\"Remove Puddle Jumper…\"", StringComparison.Ordinal);
        Assert.True(all > 0);
        Assert.DoesNotContain("Remove sharing", settings, StringComparison.Ordinal);   // sharing is removed with the app, never on its own
        Assert.EndsWith("Style=\"{DynamicResource Brand.Style.Button.QuietDanger}\" ", settings[..all], StringComparison.Ordinal);
    }
}
