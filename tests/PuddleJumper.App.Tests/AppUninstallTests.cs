// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using PjPack;
using PuddleJumper.App;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper removing itself after the proxy (issue sgc-labs/Chappaai#193): the plan, the command, and what is said. Nothing here starts a real installer.</summary>
public sealed class AppUninstallTests
{
    private const string Code = "{0A1B2C3D-4E5F-6789-ABCD-EF0123456789}";
    private const string ProgramFiles = @"C:\Program Files";
    private const string Installed = @"C:\Program Files\PuddleJumper\current\";
    private const string System32 = @"C:\Windows\System32";

    private static string[] Asked(params string[] codes) => codes;

    [Fact]
    public void ARealProductCodeIsBracesAroundAGuidAndNothingElse()
    {
        Assert.True(AppUninstall.IsProductCode(Code));
        Assert.True(AppUninstall.IsProductCode(Code.ToLowerInvariant()));
        foreach (string bad in new[] { "", " ", Code.Trim('{', '}'), Code + " ", " " + Code, Code + " /qn", "{1}", "{0A1B2C3D-4E5F-6789-ABCD-EF012345678Z}", Code + "\n", "PuddleJumper" })
        {
            Assert.False(AppUninstall.IsProductCode(bad), $"'{bad}' passed as a product code");
        }
        Assert.False(AppUninstall.IsProductCode(null));
    }

    [Fact]
    public void TheInstalledCopyIsTheOneInProgramFilesAndNoOtherFolder()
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
    public void ACopyThatIsNotTheInstalledOneHasNoPlanAndNothingIsAskedOfWindows()
    {
        int asked = 0;
        AppUninstallPlan? plan = AppUninstall.Plan(@"C:\Downloads\PuddleJumper", ProgramFiles, _ => { asked++; return Asked(Code); });
        Assert.Null(plan);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void OneWellFormedCodeFromTheUpgradeCodeIsRemovedByThatCode()
    {
        string? upgrade = null;
        AppUninstallPlan? plan = AppUninstall.Plan(Installed, ProgramFiles, u => { upgrade = u; return Asked(Code); });
        Assert.Equal(new AppUninstallPlan(UninstallKind.Package, Code), plan);
        Assert.Equal(AppUninstall.UpgradeCode, upgrade);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void NoCodeOrSeveralFallBackToTheInstalledAppsPage(int count)
    {
        string[] codes = [.. Enumerable.Range(0, count).Select(i => Code.Replace('0', (char)('1' + i)))];
        Assert.Equal(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null), AppUninstall.Plan(Installed, ProgramFiles, _ => codes));
    }

    [Fact]
    public void ACodeThatIsNotAProductCodeIsNeverUsed()
    {
        Assert.Equal(UninstallKind.InstalledAppsPage, AppUninstall.Plan(Installed, ProgramFiles, _ => Asked(Code + " /qn"))!.Kind);
        Assert.Equal(UninstallKind.InstalledAppsPage, AppUninstall.Plan(Installed, ProgramFiles, _ => Asked("x"))!.Kind);
    }

    [Theory]
    [InlineData(typeof(Win32Exception))]
    [InlineData(typeof(DllNotFoundException))]
    [InlineData(typeof(EntryPointNotFoundException))]
    [InlineData(typeof(InvalidOperationException))]
    public void WindowsNotAnsweringFallsBackToTheInstalledAppsPage(Type error)
    {
        AppUninstallPlan? plan = AppUninstall.Plan(Installed, ProgramFiles, _ => throw (Exception)Activator.CreateInstance(error)!);
        Assert.Equal(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null), plan);
    }

    [Fact]
    public void TheRealLookupAgainstThisPcFindsNothingForTheCopyBeingTestedAndStartsNothing()
    {
        // run from a build folder: not the installed copy, so Windows is not even asked
        Assert.Null(AppUninstall.PlanForThisCopy());
    }

    [Fact]
    public void ThePackageRemovalIsWindowsInstallerByFullPathForThatOnePackageWithWindowsPermissionQuestion()
    {
        ProcessStartInfo info = AppUninstall.PackageRemoval(Code, System32);
        Assert.Equal(@"C:\Windows\System32\msiexec.exe", info.FileName);
        Assert.Equal("/x " + Code + " /passive /norestart", info.Arguments);   // progress only: the person has answered twice already, and no restart by itself
        Assert.True(info.UseShellExecute);
        Assert.Equal("runas", info.Verb);
        Assert.Throws<ArgumentException>(() => AppUninstall.PackageRemoval(Code + " /qn", System32));
        Assert.Throws<ArgumentException>(() => AppUninstall.PackageRemoval("", System32));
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
    public void APackagePlanStartsTheInstallerOnceAndSaysItStarted()
    {
        Starter s = new();
        Assert.Equal(UninstallStart.Started, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, Code), System32, s.Start));
        Assert.Equal("/x " + Code + " /passive /norestart", Assert.Single(s.Started).Arguments);
    }

    [Fact]
    public void APackagePlanWithoutAGoodCodeOpensTheInstalledAppsPageInstead()
    {
        Starter s = new();
        Assert.Equal(UninstallStart.OpenedInstalledApps, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, "nonsense /qn"), System32, s.Start));
        ProcessStartInfo info = Assert.Single(s.Started);
        Assert.Equal(AppUninstall.InstalledAppsAddress, info.FileName);
        Assert.True(info.UseShellExecute);
        Assert.Empty(info.Arguments);
        Assert.NotEqual("runas", info.Verb);
    }

    [Fact]
    public void TheInstalledAppsPlanOpensOnlyWindowsOwnSettingsPage()
    {
        Starter s = new(noProcess: true);   // the shell often gives no process for a page
        Assert.Equal(UninstallStart.OpenedInstalledApps, AppUninstall.Start(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null), System32, s.Start));
        Assert.Equal("ms-settings:appsfeatures", Assert.Single(s.Started).FileName);
    }

    [Fact]
    public void NoAnswerToWindowsPermissionQuestionIsDeclinedNotAFailure()
    {
        Starter s = new(new Win32Exception(1223));
        Assert.Equal(UninstallStart.Declined, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, Code), System32, s.Start));
    }

    [Fact]
    public void AnInstallerThatCannotBeStartedIsAFailureAndSoIsOnePageThatCannotBeOpened()
    {
        Assert.Equal(UninstallStart.Failed, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, Code), System32, new Starter(new Win32Exception(2)).Start));
        Assert.Equal(UninstallStart.Failed, AppUninstall.Start(new AppUninstallPlan(UninstallKind.Package, Code), System32, new Starter(noProcess: true).Start));
        Assert.Equal(UninstallStart.Failed, AppUninstall.Start(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null), System32, new Starter(new Win32Exception(1223)).Start));
    }

    [Fact]
    public void TheQuestionSaysWhatGoesWhoIsAffectedAndWhatWindowsAsksInPlainWords()
    {
        foreach (AppUninstallPlan plan in new[] { new AppUninstallPlan(UninstallKind.Package, Code), new AppUninstallPlan(UninstallKind.InstalledAppsPage, null) })
        {
            ConfirmCopy copy = ConfirmWords.RemoveApp(plan.Kind);
            string said = copy.Question + " " + copy.Line + " " + copy.More;
            Assert.StartsWith("Remove Puddle Jumper from this PC?", said, StringComparison.Ordinal);
            Assert.Contains("settings, logs and totals are deleted", copy.Line, StringComparison.Ordinal);
            Assert.Contains("Anyone using it is moved to another volunteer", copy.Line, StringComparison.Ordinal);
            Assert.Contains("it is removed for Chappa'ai too", said, StringComparison.Ordinal);
            Assert.Contains("Windows asks for your permission for each", said, StringComparison.Ordinal);
            Assert.Contains("You can install it and set it up again later", said, StringComparison.Ordinal);
            Assert.Equal((AppUninstall.YesLabel, AppUninstall.NoLabel), (copy.Yes, copy.No));
            foreach (string jargon in new[] { "service", "msiexec", "MSI", "product code", "helper", "elevat", "uninstall hook" })
            {
                Assert.DoesNotContain(jargon, said, StringComparison.OrdinalIgnoreCase);
            }
        }
        Assert.Contains("Then Puddle Jumper closes and Windows removes it", ConfirmWords.RemoveApp(UninstallKind.Package).More, StringComparison.Ordinal);
        Assert.Contains("you press Uninstall beside Puddle Jumper", ConfirmWords.RemoveApp(UninstallKind.InstalledAppsPage).More, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWordsAfterwardsAreInPlainEnglishAndNameWhatIsLeft()
    {
        Assert.Contains("find Puddle Jumper", AppUninstall.PressUninstall, StringComparison.Ordinal);
        Assert.Contains("press Uninstall", AppUninstall.PressUninstall, StringComparison.Ordinal);
        foreach (string text in new[] { AppUninstall.PressUninstall, AppUninstall.Declined, AppUninstall.CouldNotStart })
        {
            Assert.StartsWith("Sharing is removed", text, StringComparison.Ordinal);   // the one fact that is true in every case
            Assert.DoesNotContain("service", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TheUpgradeCodeIsTheOneTheMsiCarries()
    {
        // PjPack fails a pack whose MSI carries another code (ReleaseInspector); this ties the app's copy to the packing tool's
        Assert.Equal(PackFacts.UpgradeCode, AppUninstall.UpgradeCode);
    }

    [Fact]
    public void TheAppStartsAnInstallerOnlyThroughTheOneFileThatKnowsHowAndNeverWithoutAWindow()
    {
        string source = File.ReadAllText(Repo.File("src/PuddleJumper.App/AppUninstall.cs"));
        foreach (string quiet in new[] { "/qn", "/quiet", "/qb", "/q " })
        {
            Assert.DoesNotContain(quiet, source, StringComparison.Ordinal);
        }
        foreach (string other in Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.cs").Where(f => !f.EndsWith("AppUninstall.cs", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("msiexec", File.ReadAllText(other), StringComparison.OrdinalIgnoreCase);
        }
    }
}
