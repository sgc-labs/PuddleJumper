// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Xunit;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A copy of the app that carries on with administrator rights opens web pages, Settings pages and files through <see cref="AsThePerson"/>,
/// so what it opens runs as the signed-in person (docs/for-it-departments.md). A shell start made directly would pass the rights on.
/// Every place in the app's own code that starts a program, or builds what one is started from, is on the list below with what
/// it is for; a new one, in any form (a call split over lines, a method group, a <c>new Process</c>), fails until it is listed.
/// </summary>
public sealed class AsThePersonTests
{
    /// <summary>The intended places, by file and kind, with how many of each.</summary>
    private static readonly Dictionary<string, int> Intended = new(StringComparer.Ordinal)
    {
        // The person's own start: a page, Settings page or file, opened through the desktop's shell as the signed-in person.
        ["src/PuddleJumper.App/AsThePerson.cs: UnelevatedShell"] = 2,
        // Opening the installed copy after a fix, the same way.
        ["src/PuddleJumper.App/RefusalFixes.cs: UnelevatedShell"] = 1,
        // The fix's page, handed to the start it was given: AsThePerson.Start outside the tests.
        ["src/PuddleJumper.App/RefusalFixes.cs: new ProcessStartInfo"] = 1,
        ["src/PuddleJumper.App/RefusalFixes.cs: AsThePerson"] = 1,
        // Starting again without administrator rights, through the desktop.
        ["src/PuddleJumper.App/UnelevatedStart.cs: UnelevatedShell"] = 2,
        // The licence and the other pages (online, or Notepad for the copy beside the app), handed to AsThePerson.Start.
        // The third is no start: the name in the window that saves a report reads like one.
        ["src/PuddleJumper.App/AboutWindow.xaml.cs: new ProcessStartInfo"] = 3,
        ["src/PuddleJumper.App/AboutWindow.xaml.cs: AsThePerson"] = 1,
        // Windows Security, the network page of Windows' Settings and the download page, all opened in one place with AsThePerson.Start.
        ["src/PuddleJumper.App/MainWindow.Notices.cs: new ProcessStartInfo"] = 1,
        ["src/PuddleJumper.App/MainWindow.Notices.cs: AsThePerson"] = 1,
        // Windows' list of installed apps, and the setup program's own removal.
        ["src/PuddleJumper.App/AppUninstall.cs: new ProcessStartInfo"] = 2,
        // Settings' removal: the list of installed apps through AsThePerson.Start; the setup program with this copy's rights,
        // because removing the app needs them and its engine asks Windows itself (never "runas").
        ["src/PuddleJumper.App/SettingsWindow.xaml.cs: Process.Start"] = 1,
        ["src/PuddleJumper.App/SettingsWindow.xaml.cs: AsThePerson"] = 1,
        // netsh, to read which ports Windows keeps for itself: no window, its privileges taken away.
        ["src/PuddleJumper.Core/SnowflakeWindows.cs: new ProcessStartInfo"] = 1,
        ["src/PuddleJumper.Core/SnowflakeWindows.cs: ScExe.StartWithoutPrivileges"] = 1,
    };

    [Fact]
    public void EveryProgramTheAppStartsIsOneItMeansToStart() =>
        ProgramStarts.AssertOnlyTheIntended(Repo.Root, ["src/PuddleJumper.App", "src/PuddleJumper.Core"], Intended);

    [Fact]
    public void AWindowGivenAStartIsGivenThePersonsStart()
    {
        string about = ProgramStarts.CodeOnly(AppSource.Of("AboutWindow"));
        string fixes = ProgramStarts.CodeOnly(File.ReadAllText(Path.Join(Repo.Root, "src", "PuddleJumper.App", "RefusalFixes.cs")));
        Assert.Contains("this(AsThePerson.Start, AppContext.BaseDirectory, PuddleJumperMark.PrefersStill, news)", about, StringComparison.Ordinal);
        Assert.Contains("ApplyAsync(fix, App.HandOver, AsThePerson.Start, TellOver(owner))", fixes, StringComparison.Ordinal);
    }
}
