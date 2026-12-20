// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using PuddleJumper.App;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper removing itself after the proxy: the plan, the command, and what is said. No real setup program is started.</summary>
public sealed class AppUninstallTests
{
    private const string ProgramFiles = @"C:\Program Files";
    private const string Installed = @"C:\Program Files\PuddleJumper\current\";
    private const string ProgramData = @"C:\ProgramData";
    private const string Setup = @"C:\ProgramData\Package Cache\{0A1B2C3D-4E5F-6789-ABCD-EF0123456789}\PuddleJumperSetup-0.9.0.exe";

    private static string[] Asked(params string[] setups) => setups;

    private static AppUninstallPlan? PlanFor(string appDir, Func<string, IReadOnlyList<string>> setups, Func<string, bool>? exists = null) =>
        AppUninstall.Plan(appDir, ProgramFiles, setups, ProgramData, exists ?? (_ => true));

    [Fact]
    public void OnlyThePackageCacheSetupCounts()
    {
        Assert.True(AppUninstall.IsCachedSetup(Setup, ProgramData));
        Assert.True(AppUninstall.IsCachedSetup(Setup.ToLowerInvariant(), ProgramData + "\\"));
        foreach (string bad in new[]
        {
            "", "PuddleJumperSetup.exe", @"D:\Downloads\PuddleJumperSetup-0.9.0.exe", @"C:\ProgramData\Package Cache\PuddleJumperSetup.exe",
            @"C:\ProgramData\Package Cache\{X}\sub\PuddleJumperSetup.exe", @"C:\ProgramData\Package Cache\{X}\..\..\Temp\evil.exe", @"C:\ProgramData\Package Cache\{X}\setup.msi",
            Setup + "\" /uninstall", "\"" + Setup + "\"", @"D:\ProgramData\Package Cache\{X}\PuddleJumperSetup.exe", @"C:\ProgramData\Package Cache2\{X}\PuddleJumperSetup.exe",
            @"C:\PROGRA~3\Package Cache\{X}\PuddleJumperSetup.exe" + "\0",
        })
        {
            Assert.False(AppUninstall.IsCachedSetup(bad, ProgramData), $"'{bad}' passed as the cached setup program");
        }
        Assert.False(AppUninstall.IsCachedSetup(null, ProgramData));
        Assert.False(AppUninstall.IsCachedSetup(Setup, "ProgramData"));
    }

    [Fact]
    public void OnlyTheProgramFilesCopyIsInstalled()
    {
        Assert.True(AppUninstall.IsInstalledCopy(Installed, ProgramFiles));
        Assert.True(AppUninstall.IsInstalledCopy(@"c:\program files\puddlejumper\CURRENT", ProgramFiles + "\\"));
        foreach (string elsewhere in new[] { @"C:\Downloads\PuddleJumper\current\", @"C:\Program Files\PuddleJumper\", @"C:\Program Files\PuddleJumper\current\sub", @"C:\Program Files (x86)\PuddleJumper\current\", @"D:\Program Files\PuddleJumper\current\", "current", "" })
        {
            Assert.False(AppUninstall.IsInstalledCopy(elsewhere, ProgramFiles), $"'{elsewhere}' counted as the installed copy");
        }
        Assert.False(AppUninstall.IsInstalledCopy(Installed, ""));
        Assert.False(AppUninstall.IsInstalledCopy(Installed, "Program Files"));
    }

    [Fact]
    public void AnotherCopyGetsNoPlanAndAsksNothing()
    {
        int asked = 0;
        AppUninstallPlan? plan = PlanFor(@"C:\Downloads\PuddleJumper", _ => { asked++; return Asked(Setup); });
        Assert.Null(plan);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void TheCachedSetupIsFoundByUpgradeCode()
    {
        string? upgrade = null;
        AppUninstallPlan? plan = PlanFor(Installed, u => { upgrade = u; return Asked(Setup); });
        Assert.Equal(new AppUninstallPlan(UninstallKind.Package, Setup), plan);
        Assert.Equal(AppUninstall.BundleUpgradeCode, upgrade);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void NoSetupOrSeveralFallBackToTheInstalledAppsPage(int count)
    {
        string[] setups = [.. Enumerable.Range(0, count).Select(i => Setup.Replace("0.9.0", "0.9." + i, StringComparison.Ordinal))];
        Assert.Equal(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null), PlanFor(Installed, _ => setups));
    }

    [Fact]
    public void ASetupOutsideThePackageCacheOrNotThereIsNeverUsed()
    {
        Assert.Equal(UninstallKind.InstalledAppsPage, PlanFor(Installed, _ => Asked(@"D:\Downloads\PuddleJumperSetup-0.9.0.exe"))!.Kind);
        Assert.Equal(UninstallKind.InstalledAppsPage, PlanFor(Installed, _ => Asked("x"))!.Kind);
        Assert.Equal(UninstallKind.InstalledAppsPage, PlanFor(Installed, _ => Asked(Setup), _ => false)!.Kind);   // Windows names a program that is gone
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(System.Security.SecurityException))]
    [InlineData(typeof(InvalidOperationException))]
    public void WindowsNotAnsweringFallsBackToTheInstalledAppsPage(Type error)
    {
        AppUninstallPlan? plan = PlanFor(Installed, _ => throw (Exception)Activator.CreateInstance(error)!);
        Assert.Equal(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null), plan);
    }

    [Fact]
    public void ATestBuildFindsNoPlanOnThisPc()
    {
        // run from a build folder: not the installed copy, so Windows is not even asked
        Assert.Null(AppUninstall.PlanForThisCopy());
    }

    [Fact]
    public void RemovalRunsTheSetupPassiveWithoutRunas()
    {
        ProcessStartInfo info = AppUninstall.SetupRemoval(Setup, ProgramData);
        Assert.Equal(Setup, info.FileName);
        Assert.Equal("/uninstall /passive /norestart", info.Arguments);   // progress only: the person has answered the app already, and no restart by itself
        Assert.True(info.UseShellExecute);
        // never "runas": the setup window is a .NET Framework program, and an elevated one would take the variables of HKCU\Environment; WiX's engine asks
        // Windows' permission itself, for its own elevated part only
        Assert.Equal("", info.Verb);
        Assert.Throws<ArgumentException>(() => AppUninstall.SetupRemoval(@"D:\Downloads\PuddleJumperSetup-0.9.0.exe", ProgramData));
        Assert.Throws<ArgumentException>(() => AppUninstall.SetupRemoval("", ProgramData));
    }

    private sealed class Starter(Exception? error = null, bool noProcess = false)
    {
        public List<ProcessStartInfo> Started { get; } = [];

        public Process? Start(ProcessStartInfo info)
        {
            Started.Add(info);
            if (error is not null) { throw error; }
            return noProcess ? null : Process.GetCurrentProcess();   // only ever disposed by the caller: it starts nothing
        }
    }

    [Fact]
    public void ASetupPlanStartsTheSetupOnceAndSaysItStarted()
    {
        Starter s = new();
        Assert.Equal(UninstallStart.Started, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, Setup), ProgramData, s.Start));
        Assert.Equal("/uninstall /passive /norestart", Assert.Single(s.Started).Arguments);
    }

    [Fact]
    public void ANonCachedSetupInAPlanOpensInstalledAppsInstead()
    {
        Starter s = new();
        Assert.Equal(UninstallStart.OpenedInstalledApps, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, "nonsense /qn"), ProgramData, s.Start));
        ProcessStartInfo info = Assert.Single(s.Started);
        Assert.Equal(AppUninstall.InstalledAppsAddress, info.FileName);
        Assert.True(info.UseShellExecute);
        Assert.Empty(info.Arguments);
        Assert.NotEqual("runas", info.Verb);
    }

    [Fact]
    public void TheInstalledAppsPlanOpensSettingsOnly()
    {
        Starter s = new(noProcess: true);   // the shell often gives no process for a page
        Assert.Equal(UninstallStart.OpenedInstalledApps, AppUninstall.Start(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null), ProgramData, s.Start));
        Assert.Equal("ms-settings:appsfeatures", Assert.Single(s.Started).FileName);
    }

    [Fact]
    public void ACancelledStartIsAFailure()
    {
        // the setup is started without "runas", so its permission question comes later, from the setup, which says the answer on its own page
        Starter s = new(new Win32Exception(1223));
        Assert.Equal(UninstallStart.Failed, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, Setup), ProgramData, s.Start));
    }

    [Fact]
    public void SetupOrPageThatWillNotStartIsAFailure()
    {
        Assert.Equal(UninstallStart.Failed, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, Setup), ProgramData, new Starter(new Win32Exception(2)).Start));
        Assert.Equal(UninstallStart.Failed, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, Setup), ProgramData, new Starter(noProcess: true).Start));
        Assert.Equal(UninstallStart.Failed, AppUninstall.Start(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null), ProgramData, new Starter(new Win32Exception(1223)).Start));
    }

    [Fact]
    public void TheRemoveQuestionSaysWhatGoesWhoAndWhatWindowsAsks()
    {
        foreach (AppUninstallPlan plan in new[] { new AppUninstallPlan(UninstallKind.Package, Setup), new AppUninstallPlan(UninstallKind.InstalledAppsPage, null) })
        {
            ConfirmCopy copy = ConfirmWords.RemoveApp(plan.Kind);
            string said = copy.Question + " " + copy.Line + " " + copy.More;
            Assert.StartsWith("Remove Puddle Jumper from this PC?", said, StringComparison.Ordinal);
            Assert.Contains("settings, logs and totals are deleted", copy.Line, StringComparison.Ordinal);
            Assert.Contains("Anyone using it is moved to another volunteer's computer", copy.Line, StringComparison.Ordinal);
            Assert.DoesNotContain("Chappa'ai", said, StringComparison.Ordinal);
            Assert.Contains("Windows asks for your permission for each", said, StringComparison.Ordinal);
            Assert.Contains("You can install it and start sharing again later", said, StringComparison.Ordinal);
            Assert.Equal((AppUninstall.YesLabel, AppUninstall.NoLabel), (copy.Yes, copy.No));
            foreach (string jargon in new[] { "service", "msiexec", "MSI", "product code", "helper", "elevat", "uninstall hook" })
            {
                Assert.DoesNotContain(jargon, said, StringComparison.OrdinalIgnoreCase);
            }
        }
        Assert.Contains("Then Puddle Jumper closes and Windows removes it", ConfirmWords.RemoveApp(UninstallKind.Package).More, StringComparison.Ordinal);
        Assert.Contains("you press Uninstall beside Puddle Jumper (on Windows 11, under its three dots)", ConfirmWords.RemoveApp(UninstallKind.InstalledAppsPage).More, StringComparison.Ordinal);   // Windows 11 keeps Uninstall in a menu
    }

    [Fact]
    public void TheNoticesAfterwardsAreInPlainWords()
    {
        Assert.Contains("find Puddle Jumper", AppUninstall.PressUninstall.Text, StringComparison.Ordinal);
        Assert.Contains("press Uninstall", AppUninstall.PressUninstall.Text, StringComparison.Ordinal);
        Assert.Null(AppUninstall.PressUninstall.Fix);   // the list is already open: Close only
        Assert.Equal("Open installed apps", AppUninstall.CouldNotStart.Fix);   // every fix is a button (DESIGN_SYSTEM.md section 11)
        Assert.Contains("Press Open installed apps", AppUninstall.CouldNotStart.Text, StringComparison.Ordinal);   // the line names the button beside it
        Assert.Null(AppUninstall.ListDidNotOpen.Fix);   // the list itself did not open: a button that opens it would fail the same way
        Assert.Contains("find Puddle Jumper and press Uninstall", AppUninstall.ListDidNotOpen.Text, StringComparison.Ordinal);
        Assert.Contains("Open Start, type Add or remove programs", AppUninstall.ListDidNotOpen.Text, StringComparison.Ordinal);   // with no button, the way there is named (Start's search opens the list on Windows 10 and 11)
        foreach (UninstallNotice notice in AppUninstall.AllNotices)
        {
            Assert.Contains("Sharing is removed", notice.Statement + ". " + notice.Text, StringComparison.Ordinal);   // the one fact that is true in every case
            Assert.DoesNotContain("service", notice.Statement + notice.Text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Settings, then Apps", notice.Text, StringComparison.Ordinal);   // no steps to follow by hand where a button does it
        }
    }

    [Fact]
    public void TheUpgradeCodeIsTheOneTheSetupCarries() =>
        Assert.Contains($"UpgradeCode=\"{AppUninstall.BundleUpgradeCode}\"", File.ReadAllText(Repo.File("installer/Bundle.wxs")), StringComparison.Ordinal);

    [Fact]
    public void OnlyOneFileStartsSetupsAndNeverQuietly()
    {
        string source = File.ReadAllText(Repo.File("src/PuddleJumper.App/AppUninstall.cs"));
        foreach (string quiet in new[] { "/qn", "/quiet", "/qb", "/q ", "/silent" })
        {
            Assert.DoesNotContain(quiet, source, StringComparison.Ordinal);
        }
        foreach (string other in Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.cs").Where(f => !f.EndsWith("AppUninstall.cs", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("msiexec", File.ReadAllText(other), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("/uninstall", File.ReadAllText(other), StringComparison.OrdinalIgnoreCase);
        }
    }
}
