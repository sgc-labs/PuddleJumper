// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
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
    private readonly string _programFiles = Path.Join(Path.GetTempPath(), "pjfix-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(_programFiles)) { Directory.Delete(_programFiles, recursive: true); }
    }

    private string Install()
    {
        string root = Path.Join(_programFiles, "PuddleJumper");
        _ = Directory.CreateDirectory(Path.Join(root, "current"));
        File.WriteAllText(Path.Join(root, "current", "PuddleJumper.App.exe"), "x");
        File.WriteAllText(Path.Join(root, "current", "PuddleJumper.Elevated.exe"), "x");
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
    public void ACheckedInstalledCopyIsOpenedByItsApp()
    {
        string root = Install();
        string? checkedFile = null;
        ElevatedFix? fix = RefusalFixes.Find(Downloads, _programFiles, f => { checkedFile = f; return null; });
        Assert.Equal(ElevatedFixKind.OpenInstalledCopy, fix!.Kind);
        Assert.Equal(Path.Join(root, "current", "PuddleJumper.App.exe"), fix.Target);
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
        File.Delete(Path.Join(root, "current", "PuddleJumper.Elevated.exe"));
        Assert.Equal(ElevatedFixKind.GetInstaller, RefusalFixes.Find(Downloads, _programFiles, _ => null)!.Kind);
    }

    [Fact]
    public void ARefusedInstalledCopyIsNotSentBackToItself()
    {
        string root = Install();
        string itself = Path.Join(root, "current", "PuddleJumper.Elevated.exe").ToUpperInvariant();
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
        Assert.Equal(RefusalFixes.InstalledApp, Path.Join("current", "PuddleJumper.App.exe"));
    }

    [Fact]
    public void OpeningTheInstalledCopyOnlyHandsOver()
    {
        string? handedTo = null;
        int opened = 0;
        RefusalFixes.Apply(new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, @"C:\Program Files\PuddleJumper\current\PuddleJumper.App.exe"), p => { handedTo = p; return true; }, _ => { opened++; return null; }, NothingToTell);
        Assert.Equal(@"C:\Program Files\PuddleJumper\current\PuddleJumper.App.exe", handedTo);
        Assert.Equal(0, opened);
    }

    [Fact]
    public void DownloadButtonOpensThePageAndStartsNoProgram()
    {
        ProcessStartInfo? started = null;
        string? handedTo = null;
        RefusalFixes.Apply(new ElevatedFix(ElevatedFixKind.GetInstaller, RefusalFixes.DownloadPage), p => { handedTo = p; return true; }, s => { started = s; return null; }, NothingToTell);
        Assert.Null(handedTo);
        Assert.Equal(RefusalFixes.DownloadPage, started!.FileName);
        Assert.True(started.UseShellExecute);   // the address is given to Windows, which opens the person's own browser
    }

    [Fact]
    public void TheHandleOfTheProgramThatOpenedThePageIsLetGo()
    {
        using Watched handle = new();
        RefusalFixes.Apply(new ElevatedFix(ElevatedFixKind.GetInstaller, RefusalFixes.DownloadPage), _ => true, _ => handle, NothingToTell);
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

    private static void NothingToTell(RefusalFixes.FixNotOpened said) => Assert.Fail(said.ToString());

    [Fact]
    public async Task OnlyAPageIsOpenedOffTheWindowsThread()
    {
        int window = Environment.CurrentManagedThreadId, copy = 0;
        Task handed = RefusalFixes.Away(new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, @"C:\x\y.exe"), () => copy = Environment.CurrentManagedThreadId);
        Assert.True(handed.IsCompleted);
        Assert.Equal(window, copy);
        using ManualResetEventSlim letGo = new();
        Task opening = RefusalFixes.Away(RefusalFixes.InstallAgain, () => letGo.Wait(TimeSpan.FromSeconds(20)));
        Assert.False(opening.IsCompleted);   // the window is not held while Windows takes its time
        letGo.Set();
        await opening;
    }

    [Theory]
    [InlineData(false, "The download page did not open", "In your browser, go to", "github.com/sgc-labs/PuddleJumper/releases")]
    [InlineData(true, "Windows Security did not open", "Search Start for Windows Security.", "")]
    public void AFixWhosePageDoesNotOpenSaysWhereToGo(bool firewall, string statement, string line, string address)
    {
        List<RefusalFixes.FixNotOpened> told = [];
        RefusalFixes.FixNotOpened said = new(statement, line, address);
        ElevatedFix fix = firewall ? ElevatedFix.FirewallSettings : RefusalFixes.InstallAgain;
        RefusalFixes.Apply(fix, _ => true, _ => throw new Win32Exception(1155), told.Add);
        RefusalFixes.Apply(fix, _ => true, _ => throw new InvalidOperationException("no browser"), told.Add);
        Assert.Equal([said, said], told);
    }

    [Fact]
    public void AnInstalledCopyThatDoesNotOpenIsToldOnlyByWhoOpensIt() =>
        RefusalFixes.Apply(new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, @"C:\x\y.exe"), _ => false, _ => null, NothingToTell);

    [Fact]
    public void CouldNotOpenIsShortNamesStartMenuNotHelper()
    {
        Assert.True(RefusalFixes.CouldNotOpen.Length <= 200 && !RefusalFixes.CouldNotOpen.Contains((char)92));   // short and no path
        Assert.Contains("Start menu", RefusalFixes.CouldNotOpen, StringComparison.Ordinal);   // true: the installer makes one Start menu entry (docs\packaging-puddle-jumper.md)
        Assert.DoesNotContain("helper", RefusalFixes.CouldNotOpen, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(TrayModel.Close + " in the tray menu, then", RefusalFixes.CouldNotOpen, StringComparison.Ordinal);   // this copy is still open, and the Start menu would only show it again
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
        Assert.Equal(RefusalFixes.StartSharing, RefusalFixes.HeadlinesFor(PuddleJumper.Core.SnowflakeInstall.OperationName));
        Assert.Equal(RefusalFixes.Countries, RefusalFixes.HeadlinesFor(PuddleJumper.Core.SnowflakeGeoIpUpdate.OperationName));
        Assert.Equal(RefusalFixes.Saved, RefusalFixes.HeadlinesFor(PuddleJumper.Core.SnowflakeSettingsChange.OperationName));
        Assert.Equal(ProgressHeadlines.Plain, RefusalFixes.HeadlinesFor("something-new"));
        Assert.Equal(("Sharing has started", "Sharing did not start"), (RefusalFixes.StartSharing.Done, RefusalFixes.StartSharing.Failed));
        Assert.Equal(("Settings are saved", "Settings were not saved"), (RefusalFixes.Saved.Done, RefusalFixes.Saved.Failed));
        Assert.Equal(("The logs are deleted", "Not all logs were deleted"), (RefusalFixes.LogsDeleted.Done, RefusalFixes.LogsDeleted.Failed));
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
    }

    [Fact]
    public void TheInstallerTestClosesOnlyTheWindowThatSaysTheSettingsAreSaved() => Sta.Run(() =>
    {
        // docs\audit\lifecycle.json names the window by its title: Settings has a Close of the same name, and so has the window that says the save failed
        using var config = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Repo.File("docs/audit/lifecycle.json")));
        string rule = Assert.Single(config.RootElement.GetProperty("sharing").GetProperty("rules").EnumerateArray().Select(r => r.GetString()!), r => r.Contains("AClose", StringComparison.Ordinal));
        Match named = Regex.Match(rule, @"^in\[(.+?)\]:AClose=\^Close\$$");
        Assert.True(named.Success, rule);
        Regex title = new(named.Groups[1].Value, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));   // as PowerShell's -match, which the test uses
        // the change the test saves is the monthly limit
        ProgressHeadlines limit = RefusalFixes.SaveHeadlinesFor(new Dictionary<string, System.Text.Json.JsonElement> { ["capGB"] = System.Text.Json.JsonSerializer.SerializeToElement(100) });
        string Ended(ProgressHeadlines job, bool done)
        {
            ProgressWindow w = new(MainWindow.AppName) { Headlines = job };
            Assert.DoesNotMatch(title, w.Title);   // still working
            w.End(new ElevatedResult(done, done ? null : "It did not work.", Undone: !done));
            string said = w.Title;
            w.Close();
            return said;
        }
        Assert.Matches(title, Ended(limit, done: true));
        Assert.DoesNotMatch(title, Ended(limit, done: false));
        Assert.All(RefusalFixes.AllHeadlines.Where(j => j != limit), j => { Assert.DoesNotMatch(title, Ended(j, done: true)); Assert.DoesNotMatch(title, Ended(j, done: false)); });
        // and no window of the app has it from the start
        string[] own = [.. Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*Window.xaml").Select(f => Regex.Match(File.ReadAllText(f), "^ +Title=\"([^\"]+)\"", RegexOptions.Multiline).Groups[1].Value)];
        Assert.Contains("Puddle Jumper settings", own);
        Assert.All(own, t => { Assert.NotEmpty(t); Assert.DoesNotMatch(title, t); });
    });

    [Fact]
    public void DeleteLogsEndsOnTheLogsOnlyWhenThatIsAllItDoes()
    {
        static System.Text.Json.JsonElement J(object v) => System.Text.Json.JsonSerializer.SerializeToElement(v);
        Assert.Equal(RefusalFixes.LogsDeleted, RefusalFixes.SaveHeadlinesFor(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = J(false), ["deleteLogs"] = J(true) }));
        Assert.Equal(RefusalFixes.Saved, RefusalFixes.SaveHeadlinesFor(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = J(false), ["deleteLogs"] = J(true), ["capacity"] = J(5) }));   // other changes saved with it
        Assert.Equal(RefusalFixes.Saved, RefusalFixes.SaveHeadlinesFor(new Dictionary<string, System.Text.Json.JsonElement> { ["keepLogs"] = J(false) }));   // turning logs off deletes nothing
        Assert.Contains("RefusalFixes.SaveHeadlinesFor(changes)", AppSource.Of("SettingsWindow"), StringComparison.Ordinal);
    }

    [Fact]
    public void HelperButtonsAllGoThroughRunWithProgress()
    {
        // A button that called the launcher by itself would show the refusal without its button.
        foreach (string window in new[] { "MainWindow", "SettingsWindow" })
        {
            string code = AppSource.Of(window);
            Assert.DoesNotContain("ElevatedLauncher.RunAsync", code, StringComparison.Ordinal);
            Assert.DoesNotContain("ElevatedFlow.RunAsync", code, StringComparison.Ordinal);
            Assert.Contains("RefusalFixes.RunWithProgress", code, StringComparison.Ordinal);
        }
    }
}
