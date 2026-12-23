// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

public sealed partial class PjVocabularyTests
{
    [Fact]
    public void TheOneRemovalIsNamedAndQuiet()
    {
        string settings = File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml"));
        int all = settings.IndexOf("Content=\"Remove Puddle Jumper…\"", StringComparison.Ordinal);
        Assert.True(all > 0);
        Assert.DoesNotContain("Remove sharing", settings, StringComparison.Ordinal);   // sharing is removed with the app, never on its own
        Assert.EndsWith("Style=\"{DynamicResource Brand.Style.Button.QuietDanger}\" ", settings[..all], StringComparison.Ordinal);
        int logs = settings.IndexOf("Content=\"Delete logs…\"", StringComparison.Ordinal);
        Assert.True(logs > 0);
        Assert.EndsWith("Style=\"{DynamicResource Brand.Style.Button.QuietDanger}\" ", settings[..logs], StringComparison.Ordinal);
    }

    private static IEnumerable<string> SettingsSentences()
    {
        yield return SettingsWindow.LogsNoteText;
        yield return SettingsWindow.DeleteLogsNoteText;
        yield return SettingsWindow.SpeedNoteText;
        yield return SettingsWindow.PermissionNotGiven;
        yield return SettingsWindow.SpreadWithoutAmount;
        yield return SettingsWindow.SpeedGuideText;
        yield return SettingsWindow.StandardText;   // what a standard account reads in place of the buttons
        yield return SettingsWindow.StandardSaveHelp;
        foreach (GeoIpState state in Enum.GetValues<GeoIpState>())
        {
            foreach (bool fixable in new[] { false, true }) { yield return SettingsWindow.CountryReason(new GeoIpReport(state, new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc), fixable)); }
        }
        yield return SettingsWindow.CountryReason(null);
    }
}
