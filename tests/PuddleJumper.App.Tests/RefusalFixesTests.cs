// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Sgc.Core;
using Sgc.Shell;
using PuddleJumper.App;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The button beside a refusal for a folder the person can change (issue sgc-labs/Chappaai#186): the installed copy when there is one, otherwise the download page,
/// what pressing it does, and that the progress window shows it. Nothing here starts a program, opens a browser or looks at the real Program Files.
/// </summary>
public sealed class RefusalFixesTests : IDisposable
{
    private readonly string _programFiles = Path.Combine(Path.GetTempPath(), "pjfix-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(_programFiles)) { Directory.Delete(_programFiles, recursive: true); }
    }

    private string Install()
    {
        string root = Path.Combine(_programFiles, "PuddleJumper");
        _ = Directory.CreateDirectory(Path.Combine(root, "current"));
        File.WriteAllText(Path.Combine(root, "Puddle Jumper.exe"), "x");
        File.WriteAllText(Path.Combine(root, "current", "PuddleJumper.Elevated.exe"), "x");
        return root;
    }

    private const string Downloads = @"D:\Unzipped\PuddleJumper\PuddleJumper.Elevated.exe";

    [Fact]
    public void WithNoInstalledCopyTheDownloadPageIsOffered()
    {
        ElevatedFix? fix = RefusalFixes.Find(Downloads, _programFiles, _ => throw new InvalidOperationException("nothing is installed, so nothing is checked"));
        Assert.Equal(ElevatedFixKind.GetInstaller, fix!.Kind);
        Assert.Equal(RefusalFixes.DownloadPage, fix.Target);
    }

    [Fact]
    public void AnInstalledCopyWhoseFolderPassesTheCheckIsOpenedByItsStartingProgram()
    {
        string root = Install();
        string? checkedFile = null;
        ElevatedFix? fix = RefusalFixes.Find(Downloads, _programFiles, f => { checkedFile = f; return null; });
        Assert.Equal(ElevatedFixKind.OpenInstalledCopy, fix!.Kind);
        Assert.Equal(Path.Combine(root, "Puddle Jumper.exe"), fix.Target);
        Assert.Equal(fix.Target, checkedFile);   // the whole install folder is checked, from the program that will be started
    }

    [Fact]
    public void AnInstalledCopyThatTheCheckRefusesIsNeverOpened()
    {
        _ = Install();
        ElevatedFix? fix = RefusalFixes.Find(Downloads, _programFiles, _ => "a file in it can be changed by Users");
        Assert.Equal(ElevatedFixKind.GetInstaller, fix!.Kind);
    }

    [Fact]
    public void AHalfInstalledCopyIsNotOpened()
    {
        string root = Install();
        File.Delete(Path.Combine(root, "current", "PuddleJumper.Elevated.exe"));
        Assert.Equal(ElevatedFixKind.GetInstaller, RefusalFixes.Find(Downloads, _programFiles, _ => null)!.Kind);
    }

    [Fact]
    public void ARefusedInstalledCopyIsNotSentBackToItself()
    {
        string root = Install();
        string itself = Path.Combine(root, "current", "PuddleJumper.Elevated.exe").ToUpperInvariant();
        Assert.Equal(ElevatedFixKind.GetInstaller, RefusalFixes.Find(itself, _programFiles, _ => null)!.Kind);   // pressing it would only come back here
    }

    [Theory]
    [InlineData("")]
    [InlineData("Program Files")]
    public void WithoutAFullProgramFilesPathTheDownloadPageIsOffered(string programFiles)
    {
        Assert.Equal(ElevatedFixKind.GetInstaller, RefusalFixes.Find(Downloads, programFiles, _ => null)!.Kind);
    }

    [Fact]
    public void TheDownloadPageIsTheProjectsOwnReleasesPageOverHttps()
    {
        Assert.StartsWith("https://", RefusalFixes.DownloadPage, StringComparison.Ordinal);
        Assert.Equal(PuddleJumper.App.AboutWindow.SourceOnline + "/releases", RefusalFixes.DownloadPage);
    }

    [Fact]
    public void TheInstallFolderAndStartingProgramAreTheInstallersOwnNames()
    {
        // docs\packaging-puddle-jumper.md and the pack's own checks: Program Files\PuddleJumper, and the Start menu entry runs "Puddle Jumper.exe".
        string pack = File.ReadAllText(Repo.File("tools/PjPack/PackPlan.cs"));
        Assert.Contains($"PackId = \"{RefusalFixes.InstallFolderName}\"", pack, StringComparison.Ordinal);
        string docs = File.ReadAllText(Repo.File("docs/packaging-puddle-jumper.md"));
        Assert.Contains("`Puddle Jumper.exe` (Velopack's launcher", docs, StringComparison.Ordinal);
        Assert.Equal("Puddle Jumper.exe", RefusalFixes.LauncherName);
        Assert.Contains(RefusalFixes.LauncherName, File.ReadAllText(Repo.File("tests/PuddleJumper.App.Tests/PjInstallerTests.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void OpeningTheInstalledCopyHandsOverAndOpensNothingElse()
    {
        string? handedTo = null;
        int opened = 0;
        RefusalFixes.Apply(new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, @"C:\Program Files\PuddleJumper\Puddle Jumper.exe"), p => { handedTo = p; return true; }, _ => { opened++; return null; });
        Assert.Equal(@"C:\Program Files\PuddleJumper\Puddle Jumper.exe", handedTo);
        Assert.Equal(0, opened);
    }

    [Fact]
    public void TheDownloadButtonOpensThePageInTheBrowserAndStartsNoProgram()
    {
        ProcessStartInfo? started = null;
        string? handedTo = null;
        RefusalFixes.Apply(new ElevatedFix(ElevatedFixKind.GetInstaller, RefusalFixes.DownloadPage), p => { handedTo = p; return true; }, s => { started = s; return null; });
        Assert.Null(handedTo);
        Assert.Equal(RefusalFixes.DownloadPage, started!.FileName);
        Assert.True(started.UseShellExecute);   // the address is given to Windows, which opens the person's own browser
    }

    [Fact]
    public void TheHandleOfTheProgramThatOpenedThePageIsLetGo()
    {
        using Watched handle = new();
        RefusalFixes.Apply(new ElevatedFix(ElevatedFixKind.GetInstaller, RefusalFixes.DownloadPage), _ => true, _ => handle);
        Assert.True(handle.LetGo);
    }

    private sealed class Watched : Process
    {
        internal bool LetGo { get; private set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { LetGo = true; }
            base.Dispose(disposing);
        }
    }

    [Fact]
    public void ABrowserThatWillNotOpenIsNotACrash()
    {
        RefusalFixes.Apply(new ElevatedFix(ElevatedFixKind.GetInstaller, RefusalFixes.DownloadPage), _ => true, _ => throw new Win32Exception(1155));
    }

    [Fact]
    public void TheSentenceForAnInstalledCopyThatWillNotOpenIsPlainAndNamesAWayOn()
    {
        Assert.True(RefusalFixes.CouldNotOpen.Length <= 200 && !RefusalFixes.CouldNotOpen.Contains((char)92));   // short and no path
        Assert.Contains("Start menu", RefusalFixes.CouldNotOpen, StringComparison.Ordinal);   // true: the installer makes one Start menu entry (docs\packaging-puddle-jumper.md)
        Assert.DoesNotContain("helper", RefusalFixes.CouldNotOpen, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ARefusalWithAFixShowsItsButtonFirstAndPressingItClosesTheWindowAndActs() => Sta.Run(() =>
    {
        ElevatedFix fix = new(ElevatedFixKind.GetInstaller, "https://example.test/");
        ElevatedFix? acted = null;
        ProgressWindow w = new();
        Looks.ShowOutOfSight(w);
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        w.End(new ElevatedResult(false, ElevatedLauncher.NotProtected, Undone: true), fix, f => acted = f);
        Assert.Equal("Nothing was changed. Install the app with its installer first.", w.ASay.Text);   // 33 words: the short line, with what to do, is on show, and the whole of it behind Learn more (#17)
        Assert.Equal(ElevatedLauncher.NotProtected, w.AWhy.Text);
        Assert.Equal(Visibility.Visible, w.AMore.Visibility);
        Assert.Equal(Visibility.Visible, w.AFix.Visibility);
        Assert.Equal(Visibility.Visible, w.AClose.Visibility);   // Close is still there
        Assert.Equal("Open the download page", w.AFix.Content);
        Assert.Equal("Open the download page", System.Windows.Automation.AutomationProperties.GetName(w.AFix));
        Assert.Equal(fix.HelpText, System.Windows.Automation.AutomationProperties.GetHelpText(w.AFix));
        Assert.Same(w.AFix, Looks.Focused(w));
        Assert.True(w.AFix.IsDefault && !w.AClose.IsDefault && w.AClose.IsCancel);   // Enter presses the fix, Esc still closes
        w.AFix.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(closed);
        Assert.Same(fix, acted);
    });

    [Fact]
    public void WithoutAFixOrAnActionOrOnSuccessThereIsNoFixButton() => Sta.Run(() =>
    {
        ElevatedFix fix = new(ElevatedFixKind.OpenInstalledCopy, @"C:\x\y.exe");
        ProgressWindow noFix = new(), noAction = new(), done = new();
        noFix.End(new ElevatedResult(false, "It did not work.", Undone: true));
        noAction.End(new ElevatedResult(false, "It did not work.", Undone: true), fix);
        done.End(new ElevatedResult(true, null, Undone: false), fix, _ => { });
        foreach (ProgressWindow w in new[] { noFix, noAction, done })
        {
            Assert.Equal(Visibility.Collapsed, w.AFix.Visibility);
            Assert.True(w.AClose.IsDefault);
            w.Close();
        }
    });

    [Fact]
    public void ARunThatTurnsLogsOffOrDeletesThemStartsTheHelperWithItsSupportLogOffAndOneThatTurnsThemOnDoesNot()
    {
        // what the run itself says decides (the choice on disk is not looked at when it is given); the one way every button starts the helper reads it
        Assert.False(RefusalFixes.KeepsSupportLog(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = System.Text.Json.JsonSerializer.SerializeToElement(false) }));
        Assert.False(RefusalFixes.KeepsSupportLog(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = System.Text.Json.JsonSerializer.SerializeToElement(false), ["deleteLogs"] = System.Text.Json.JsonSerializer.SerializeToElement(true) }));
        Assert.True(RefusalFixes.KeepsSupportLog(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = System.Text.Json.JsonSerializer.SerializeToElement(true) }));
        string code = File.ReadAllText(Repo.File("src/PuddleJumper.App/RefusalFixes.cs"));
        Assert.Contains("new RunAsHelperStarter(KeepsSupportLog(args))", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ARefusalOnlyInstallingAgainFixesIsOfferedTheDownloadPage()
    {
        // sgc-labs/Chappaai#250: "Open the download page and install Puddle Jumper again" comes with that button; the one way every button runs the helper passes it on
        Assert.Equal(new ElevatedFix(ElevatedFixKind.GetInstaller, RefusalFixes.DownloadPage), RefusalFixes.InstallAgain);
        string code = File.ReadAllText(Repo.File("src/PuddleJumper.App/RefusalFixes.cs"));
        Assert.Contains("installAgain: InstallAgain", code, StringComparison.Ordinal);
        Assert.Contains(RefusalFixes.InstallAgain.ButtonText, ElevatedReasons.Say(ElevatedWhy.ProgramNotAsBuilt), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryButtonThatNeedsTheHelperGoesThroughTheOneWayThatOffersTheFix()
    {
        // A button that called the launcher by itself would show the refusal without its button.
        foreach (string file in new[] { "MainWindow.xaml.cs", "SettingsWindow.xaml.cs" })
        {
            string code = File.ReadAllText(Repo.File("src/PuddleJumper.App/" + file));
            Assert.DoesNotContain("ElevatedLauncher.RunAsync", code, StringComparison.Ordinal);
            Assert.DoesNotContain("ElevatedFlow.RunAsync", code, StringComparison.Ordinal);
            Assert.Contains("RefusalFixes.RunWithProgress", code, StringComparison.Ordinal);
        }
    }
}
