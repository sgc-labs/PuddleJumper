// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace PuddleJumper.App.Tests.Design;

/// <summary>The new Settings window as a mock-up (gallery only), assembled from the design system's components.</summary>
public partial class SettingsMock : UserControl
{
    /// <summary>Makes the mock-up; <paramref name="notesOpen"/> opens every "i" so the notes can be seen too.</summary>
    /// <param name="notesOpen">Whether the notes behind the small "i" buttons are shown.</param>
    public SettingsMock(bool notesOpen = false)
    {
        InitializeComponent();
        ASpeedNote.Text = SettingsWindow.SpeedNoteText;   // the notes that are long are the window's own words, not a second copy of them
        AMeteredAbout.Text = SettingsWindow.MeteredHelp;
        ALogsNote.Text = SettingsWindow.LogsNoteText;
        AReleasesNote.Text = SettingsWindow.ReleasesNoteText;
        if (!notesOpen) { return; }
        foreach (ToggleButton info in new[] { APeopleInfo, AMonthInfo, ASpreadInfo, ASpeedInfo, AMeteredInfo, ALogsInfo, AReleasesInfo, ACountryInfo }) { info.IsChecked = true; }
    }
}
