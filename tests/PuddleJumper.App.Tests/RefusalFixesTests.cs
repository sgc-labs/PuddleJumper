// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Sgc.Core;
using Sgc.Shell;
using PuddleJumper.App;
using PuddleJumper.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The button beside a refusal for a folder the person can change: the installed copy when there is one, otherwise the download page,
/// what pressing it does, and that the progress window shows it. The tests use a temporary Program Files and stand-ins for starting a program.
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
        File.WriteAllText(Path.Combine(root, "current", "PuddleJumper.App.exe"), "x");
        File.WriteAllText(Path.Combine(root, "current", "PuddleJumper.Elevated.exe"), "x");
        return root;
    }

    /// <summary>A refusal never names a button this app does not have; the library's words for this one do, until #278.</summary>
    [Fact]
    public void SettingsThatCannotBeReadSayToRemoveSharingAndStartAgain()
    {
        ElevatedOutcome from = new(new ElevatedResult(false, ElevatedReasons.Say(ElevatedWhy.SettingsNotUsable), Undone: true, ElevatedWhy.SettingsNotUsable), Declined: false);
        Assert.Contains("Stop sharing", from.Result.Reason, StringComparison.Ordinal);   // when the library's words fit again, RefusalFixes.WithThisAppsButtons goes
        ElevatedOutcome said = RefusalFixes.WithThisAppsButtons(from);
        Assert.Equal((false, true, ElevatedWhy.None, RefusalFixes.SettingsNotUsable), (said.Result.Done, said.Result.Undone, said.Result.Why, said.Result.Reason));
        Assert.DoesNotContain("Stop sharing", said.Result.Reason, StringComparison.Ordinal);
        Assert.True(said.Result.Reason!.Split(' ').Length <= ElevatedProgressModel.MostWordsOnShow);   // on show, not behind Learn more
        ElevatedOutcome other = new(new ElevatedResult(false, ElevatedReasons.Say(ElevatedWhy.Busy), Undone: true, ElevatedWhy.Busy), Declined: false);
        Assert.Same(other, RefusalFixes.WithThisAppsButtons(other));   // every other refusal as it came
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
    public void ACheckedInstalledCopyIsOpenedByItsApp()
    {
        string root = Install();
        string? checkedFile = null;
        ElevatedFix? fix = RefusalFixes.Find(Downloads, _programFiles, f => { checkedFile = f; return null; });
        Assert.Equal(ElevatedFixKind.OpenInstalledCopy, fix!.Kind);
        Assert.Equal(Path.Combine(root, "current", "PuddleJumper.App.exe"), fix.Target);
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
    public void EmptyOrBareProgramFilesOffersTheDownloadPage(string programFiles)
    {
        Assert.Equal(ElevatedFixKind.GetInstaller, RefusalFixes.Find(Downloads, programFiles, _ => null)!.Kind);
    }

    [Fact]
    public void TheDownloadPageIsOurReleasesPageOverHttps()
    {
        Assert.StartsWith("https://", RefusalFixes.DownloadPage, StringComparison.Ordinal);
        Assert.Equal(PuddleJumper.App.AboutWindow.SourceOnline + "/releases", RefusalFixes.DownloadPage);
    }

    [Fact]
    public void InstallPathsMatchTheInstaller()
    {
        // installer\Package.wxs: Program Files\PuddleJumper\current, and the Start menu entry runs the app there (no launcher of an installer's own)
        string package = File.ReadAllText(Repo.File("installer/Package.wxs"));
        Assert.Contains($"<Directory Id=\"InstallFolder\" Name=\"{RefusalFixes.InstallFolderName}\">", package, StringComparison.Ordinal);
        Assert.Contains("<Directory Id=\"CurrentFolder\" Name=\"current\">", package, StringComparison.Ordinal);
        Assert.Contains("Target=\"[CurrentFolder]PuddleJumper.App.exe\"", package, StringComparison.Ordinal);
        Assert.Equal(RefusalFixes.InstalledApp, Path.Combine("current", "PuddleJumper.App.exe"));
    }

    [Fact]
    public void OpeningTheInstalledCopyOnlyHandsOver()
    {
        string? handedTo = null;
        int opened = 0;
        RefusalFixes.Apply(new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, @"C:\Program Files\PuddleJumper\current\PuddleJumper.App.exe"), p => { handedTo = p; return true; }, _ => { opened++; return null; });
        Assert.Equal(@"C:\Program Files\PuddleJumper\current\PuddleJumper.App.exe", handedTo);
        Assert.Equal(0, opened);
    }

    [Fact]
    public void DownloadButtonOpensThePageAndStartsNoProgram()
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
    public void CouldNotOpenIsShortNamesStartMenuNotHelper()
    {
        Assert.True(RefusalFixes.CouldNotOpen.Length <= 200 && !RefusalFixes.CouldNotOpen.Contains((char)92));   // short and no path
        Assert.Contains("Start menu", RefusalFixes.CouldNotOpen, StringComparison.Ordinal);   // true: the installer makes one Start menu entry (docs\packaging-puddle-jumper.md)
        Assert.DoesNotContain("helper", RefusalFixes.CouldNotOpen, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RefusalShowsFixFirstAndPressingItClosesAndActs() => Sta.Run(() =>
    {
        ElevatedFix fix = new(ElevatedFixKind.GetInstaller, "https://example.test/");
        ElevatedFix? acted = null;
        ProgressWindow w = new();
        Looks.ShowOutOfSight(w);
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        w.End(new ElevatedResult(false, ElevatedLauncher.NotProtected, Undone: true), fix, f => acted = f);
        Assert.Equal("Nothing was changed. Install the app with its installer first.", w.ASay.Text);   // 33 words: the short line, with what to do, is on show, and the whole of it behind Learn more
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
    public void SupportLogFollowsTheRunsKeepLogsChoice()
    {
        // what the run itself says decides (the choice on disk is not looked at when it is given); the one way every button starts the helper reads it
        Assert.False(RefusalFixes.KeepsSupportLog(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = System.Text.Json.JsonSerializer.SerializeToElement(false) }));
        Assert.False(RefusalFixes.KeepsSupportLog(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = System.Text.Json.JsonSerializer.SerializeToElement(false), ["deleteLogs"] = System.Text.Json.JsonSerializer.SerializeToElement(true) }));
        Assert.True(RefusalFixes.KeepsSupportLog(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = System.Text.Json.JsonSerializer.SerializeToElement(true) }));
        string code = File.ReadAllText(Repo.File("src/PuddleJumper.App/RefusalFixes.cs"));
        Assert.Contains("new RunAsHelperStarter(KeepsSupportLog(args))", code, StringComparison.Ordinal);
    }

    [Fact]
    public void InstallAgainOffersTheDownloadPage()
    {
        // "Open the download page and install Puddle Jumper again" comes with that button; the one way every button runs the helper passes it on
        Assert.Equal(new ElevatedFix(ElevatedFixKind.GetInstaller, RefusalFixes.DownloadPage), RefusalFixes.InstallAgain);
        string code = File.ReadAllText(Repo.File("src/PuddleJumper.App/RefusalFixes.cs"));
        Assert.Contains("installAgain: InstallAgain", code, StringComparison.Ordinal);
        Assert.Contains(RefusalFixes.InstallAgain.ButtonText, ElevatedReasons.Say(ElevatedWhy.ProgramNotAsBuilt), StringComparison.Ordinal);
    }

    [Fact]
    public void EachJobEndsWithWordsThatNameIt()
    {
        // The progress window's statement says what was or was not done (#253), never a bare "Done"
        Assert.Equal(RefusalFixes.SetUp, RefusalFixes.HeadlinesFor(PuddleJumper.Core.SnowflakeSetup.OperationName));
        Assert.Equal(RefusalFixes.Removed, RefusalFixes.HeadlinesFor(PuddleJumper.Core.SnowflakeRemove.OperationName));
        // the update's two callers pass its headlines, so nothing else names that operation (PjUpgradeSharingTests); they name the button that was pressed
        Assert.Contains("cancel, RefusalFixes.SharingHeadlinesFor(_sharing))", File.ReadAllText(Repo.File("src/PuddleJumper.App/MainWindow.xaml.cs")), StringComparison.Ordinal);
        Assert.Contains("operation == SnowflakeUpdate.OperationName ? RefusalFixes.SharingHeadlinesFor(_sharing) : null", File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml.cs")), StringComparison.Ordinal);
        Assert.Equal(RefusalFixes.Updated, RefusalFixes.SharingHeadlinesFor(SharingProgramState.UpdateReady));
        Assert.Equal(RefusalFixes.Updated, RefusalFixes.SharingHeadlinesFor(SharingProgramState.NeedsRepair));
        Assert.Equal(RefusalFixes.Replaced, RefusalFixes.SharingHeadlinesFor(SharingProgramState.Different));
        Assert.Equal(RefusalFixes.PutBack, RefusalFixes.SharingHeadlinesFor(SharingProgramState.Missing));
        Assert.Equal(RefusalFixes.Countries, RefusalFixes.HeadlinesFor(PuddleJumper.Core.SnowflakeGeoIpUpdate.OperationName));
        Assert.Equal(RefusalFixes.Saved, RefusalFixes.HeadlinesFor(PuddleJumper.Core.SnowflakeSettingsChange.OperationName));
        Assert.Equal(ProgressHeadlines.Plain, RefusalFixes.HeadlinesFor("something-new"));
        Assert.Equal(("Sharing has started", "Sharing did not start"), (RefusalFixes.SetUp.Done, RefusalFixes.SetUp.Failed));
        Assert.Equal(("Sharing has started", "Sharing did not start"), (RefusalFixes.StartSharing.Done, RefusalFixes.StartSharing.Failed));
        Assert.Equal(("Settings are saved", "Settings were not saved"), (RefusalFixes.Saved.Done, RefusalFixes.Saved.Failed));
        Assert.Equal(("The logs are deleted", "The logs were not deleted"), (RefusalFixes.LogsDeleted.Done, RefusalFixes.LogsDeleted.Failed));
        Assert.Equal(("Sharing is removed", "Sharing was not removed"), (RefusalFixes.Removed.Done, RefusalFixes.Removed.Failed));
        Assert.Equal(("Snowflake is updated", "Snowflake was not updated"), (RefusalFixes.Updated.Done, RefusalFixes.Updated.Failed));
        Assert.Equal(("Snowflake is replaced", "Snowflake was not replaced"), (RefusalFixes.Replaced.Done, RefusalFixes.Replaced.Failed));
        Assert.Equal(("Snowflake is back", "Snowflake was not put back"), (RefusalFixes.PutBack.Done, RefusalFixes.PutBack.Failed));
        Assert.Equal(("The list of countries is updated", "The list of countries was not updated"), (RefusalFixes.Countries.Done, RefusalFixes.Countries.Failed));
        foreach (ProgressHeadlines job in RefusalFixes.AllHeadlines)
        {
            foreach (string line in new[] { job.Done, job.Failed })
            {
                foreach (string jargon in new[] { "service", "state", "elevat", "helper", "operation", "Done", "finish" })
                {
                    Assert.DoesNotContain(jargon, line, StringComparison.OrdinalIgnoreCase);
                }
                Assert.False(line.EndsWith('.'), line);   // a statement, as the window's other headlines are
            }
        }
        // Start sharing runs a settings change, but it is not a save: it passes its own words
        Assert.Contains("SnowflakeSettingsChange.OperationName, SwitchOnArguments(RealPc.UserSid()), cancel, RefusalFixes.StartSharing)", File.ReadAllText(Repo.File("src/PuddleJumper.App/MainWindow.xaml.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void DeleteLogsEndsOnTheLogsOnlyWhenThatIsAllItDoes()
    {
        static System.Text.Json.JsonElement J(object v) => System.Text.Json.JsonSerializer.SerializeToElement(v);
        Assert.Equal(RefusalFixes.LogsDeleted, RefusalFixes.SaveHeadlinesFor(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = J(false), ["deleteLogs"] = J(true) }));
        Assert.Equal(RefusalFixes.Saved, RefusalFixes.SaveHeadlinesFor(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = J(false), ["deleteLogs"] = J(true), ["capacity"] = J(5) }));   // other changes saved with it
        Assert.Equal(RefusalFixes.Saved, RefusalFixes.SaveHeadlinesFor(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = J(false) }));   // turning logs off deletes nothing
        Assert.Contains("RefusalFixes.SaveHeadlinesFor(changes)", File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void HelperButtonsAllGoThroughRunWithProgress()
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
