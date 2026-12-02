// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace Midway.App.Tests;

/// <summary>Puddle Jumper's About window (issue #172): the notice GPL-3.0 asks for, the licence, source and notices, and a plain line when one cannot be opened.</summary>
public sealed class PjAboutWindowTests
{
    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    [Fact]
    public void ItShowsTheVersionTheNoticeAndWhatSharingMeans() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath());
        Assert.StartsWith("Version ", w.AVersion.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("+", w.AVersion.Text, StringComparison.Ordinal);
        Assert.Contains("ABSOLUTELY NO WARRANTY", w.ALegal.Text, StringComparison.Ordinal);
        Assert.Contains("GNU General Public License, version 3 or later", w.ALegal.Text, StringComparison.Ordinal);
        Assert.Contains("network address", w.AShare.Text, StringComparison.Ordinal);
        Assert.NotNull(w.AMark.Source);
        w.Close();
    });

    [Fact]
    public void WithTheFilesBesideTheProgramItOpensThemInNotepadElseOnline() => Sta.Run(() =>
    {
        string dir = Path.Combine(Path.GetTempPath(), "pjabout-" + Guid.NewGuid().ToString("N")[..8]);
        _ = Directory.CreateDirectory(dir);
        try
        {
            List<ProcessStartInfo> started = [];
            PjAbout w = new(i => { started.Add(i); return null; }, dir);
            Click(w.ALicence);
            Click(w.ANotices);
            Assert.True(started[0].UseShellExecute);
            Assert.Equal(PjAbout.LicenceOnline, started[0].FileName);
            Assert.Equal(PjAbout.NoticesOnline, started[1].FileName);
            File.WriteAllText(Path.Combine(dir, "LICENSE"), "x");
            File.WriteAllText(Path.Combine(dir, "THIRD-PARTY-NOTICES.md"), "x");
            Click(w.ALicence);
            Click(w.ANotices);
            Assert.EndsWith("notepad.exe", started[2].FileName, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(Path.Combine(dir, "LICENSE"), Assert.Single(started[2].ArgumentList));
            Assert.Equal(Path.Combine(dir, "THIRD-PARTY-NOTICES.md"), Assert.Single(started[3].ArgumentList));
            Click(w.ASource);
            Assert.Equal(PjAbout.SourceOnline, started[4].FileName);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void IfSomethingCannotBeOpenedItSaysWhereToFindIt() => Sta.Run(() =>
    {
        PjAbout w = new(_ => throw new Win32Exception(1155), Path.GetTempPath());
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);
        Click(w.ASource);
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        Assert.Contains(PjAbout.SourceOnline, w.AProblem.Text, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TheVersionHasNoBuildMetadata() =>
        Assert.DoesNotContain("+", PjAbout.VersionOf(typeof(PjAbout).Assembly), StringComparison.Ordinal);
}
