// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core.Tests;

/// <summary>The helper's allowlist, and the one pinned program.</summary>
public sealed class SnowflakeOperationsTests
{
    [Fact]
    public void TheAllowlistIsExactlyTheOperationsWrittenSoFarEachUnderItsOwnName()
    {
        IReadOnlyDictionary<string, IElevatedOperation> all = SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper");
        Assert.Equal(["snowflake-geoip", "snowflake-remove", "snowflake-settings", "snowflake-setup", "snowflake-update"], all.Keys.Order(StringComparer.Ordinal));
        Assert.All(all, p => Assert.Equal(p.Key, p.Value.Name));
        Assert.All(all.Keys, name => Assert.Matches("^[a-z0-9-]{1,40}$", name));   // a name the helper's command line accepts
    }

    [Fact]
    public void TheRemovalTheInstallerStartsIsTheSameOperationAsTheRemoveButtonsWithTheSameStepsAndItsWaitsAreBounded()
    {
        IElevatedOperation button = SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper")[SnowflakeRemove.OperationName];
        IElevatedOperation installers = Make(SnowflakeOperations.UninstallRemoval);
        Assert.Equal(button.Name, installers.Name);
        Assert.IsType<SnowflakeRemove>(installers);
        Assert.Equal(button.Plan(new Dictionary<string, System.Text.Json.JsonElement>()).Select(s => s.Say), installers.Plan(new Dictionary<string, System.Text.Json.JsonElement>()).Select(s => s.Say));
        Assert.Equal(button.Plan(new Dictionary<string, System.Text.Json.JsonElement>()).Select(s => s.Irreversible), installers.Plan(new Dictionary<string, System.Text.Json.JsonElement>()).Select(s => s.Irreversible));
        Assert.Equal(TimeSpan.FromSeconds(35), SnowflakeOperations.UninstallRemoval.Waits);
        Assert.True(SnowflakeOperations.UninstallRemoval.Whole < TimeSpan.FromMinutes(1));
        // the job's one wait reaches both seams that wait (the service's stop and the folder's delete): read from the source, because the seams are the real ones
        string source = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Core", "SnowflakeOperations.cs"));
        Assert.Contains("delay => MakeRemove(new WindowsServiceManager(), new RegistryEventSources(), new ProxyFolder(delay), new WindowsSpeedLimits(), new WindowsHomeNetworkBlocks(), delay, onlyPuddleJumpers: true)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheRemovalTheInstallerStartsWhichAsksNobodyIsHeldToWhatPuddleJumperSetUp()
    {
        System.Reflection.PropertyInfo only = typeof(SnowflakeRemove).GetProperty("OnlyPuddleJumpers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.Equal(true, only.GetValue(Make(SnowflakeOperations.UninstallRemoval)));
        Assert.Equal(false, only.GetValue(SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper")[SnowflakeRemove.OperationName]));   // the button asks first, so it removes Chappa'ai's too when told to
    }

    private static IElevatedOperation Make(ElevatedUninstallJob job)
    {
        System.Reflection.MethodInfo make = typeof(ElevatedUninstallJob).GetMethod("Operation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        return (IElevatedOperation)make.Invoke(job, [new UninstallDeadline(TimeSpan.FromSeconds(35))])!;
    }

    [Fact]
    public void TheRemovalByTheInstallerTakesAwayTheSameStartValueTheAppWrites()
    {
        Assert.Equal("PuddleJumper", SnowflakeOperations.StartEntryName);   // the name 0.9.x already wrote into people's Run keys: a new name would strand theirs
        Assert.Equal(SnowflakeOperations.StartEntryName, SnowflakeOperations.UninstallRemoval.StartEntry);   // sgc-labs/Chappaai#310
        string app = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App", "App.xaml.cs"));
        Assert.Contains("StartWithWindows startup = new(SnowflakeOperations.StartEntryName);", app, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(app, @"new StartWithWindows\(|StartWithWindows \w+ = new\("));   // the one switch the app makes
        string settings = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App", "SignInStart.cs"));
        Assert.Contains("StartWithWindows Entry => new(SnowflakeOperations.StartEntryName);", settings, StringComparison.Ordinal);   // Settings' switch writes the same value (#95)
    }

    [Fact]
    public void TheRemovalByTheInstallerTakesAwayEveryChoiceTheAppKeepsForAPerson()
    {
        PersonalValues personal = Assert.IsType<PersonalValues>(SnowflakeOperations.UninstallRemoval.Personal);
        Assert.Equal(@"Software\SGC Labs\Puddle Jumper", personal.KeyPath);   // once released, a new name would strand what people have
        Assert.Equal(["StartAtSignIn", "CheckForNewVersions"], personal.Names);
        // the app writes nothing else there: each place that names the key takes the name of its value from the same list
        string[] naming = [.. Directory.EnumerateFiles(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App"), "*.cs").Where(f => File.ReadAllText(f).Contains("SnowflakeOperations.PersonalKeyPath", StringComparison.Ordinal)).Select(f => Path.GetFileName(f)!)];
        Assert.Equal(["ReleaseCheck.cs"], naming);
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App"), "*.cs"), f => File.ReadAllText(f).Contains("@\"Software\\SGC Labs\\", StringComparison.Ordinal));
        // and setup, which cannot use this project, writes the same names
        string setup = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Setup", "SetupWording.cs"));
        Assert.Equal(2, setup.Split("Key = @\"" + personal.KeyPath + "\"").Length - 1);
        Assert.All(personal.Names, n => Assert.Contains("\"" + n + "\"", setup, StringComparison.Ordinal));
    }

    [Fact]
    public void PuddleJumpersHelperIsGivenTheInstallersJobAndNothingElseIsAddedToItsMain()
    {
        string program = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Elevated", "Program.cs"));
        Assert.Contains("ElevatedEntry.RunAsync(args, SnowflakeOperations.Allowlist, \"PuddleJumper.App.exe\", SnowflakeOperations.UninstallRemoval)", program, StringComparison.Ordinal);
        Assert.Equal("--remove-for-uninstall", ElevatedUninstallJob.Argument);
    }

    [Fact]
    public void TheProgramIsLookedForBesideTheAppInASnowflakeFolder()
    {
        Assert.Equal(@"C:\Program Files\Puddle Jumper\snowflake\sgc-snowflake.exe", SnowflakeOperations.InstalledExePath(@"C:\Program Files\Puddle Jumper"));
    }

    [Fact]
    public void TheProxysFolderIsUnderProgramDataFromWindowsRecords()
    {
        Assert.EndsWith(@"\SGC Labs\Snowflake", SnowflakeProxy.RootPath, StringComparison.Ordinal);
        Assert.Equal(Path.Combine(SnowflakeProxy.RootPath, "snowflake.conf"), SnowflakeProxy.ConfPath);
        Assert.Equal(MachineFolders.Get(MachineFolder.ProgramData), Path.GetDirectoryName(Path.GetDirectoryName(SnowflakeProxy.RootPath)));
    }

    [Fact]
    public void ThePinnedHashIsTheOneChappaaiScriptsPin()
    {
        // the pin the build checks the proxy program against (snowflake\SHA256SUMS, which is this repository's)
        string sums = File.ReadAllText(Path.Combine(RepoRoot.Path, "snowflake", "SHA256SUMS"));
        Match pin = Regex.Match(sums, @"(?m)^([0-9a-f]{64})\s+\*?sgc-snowflake\.exe\s*$");
        Assert.True(pin.Success);
        Assert.Equal(SnowflakeOperations.PinnedExeSha256, pin.Groups[1].Value);
        // and the PowerShell setup's (Chappa'ai's script: only where it is in the checkout, which it is not once the apps are split)
        string scriptFile = Path.Combine(RepoRoot.Path, "tools", "ChappaaiSnowflake.ps1");
        if (File.Exists(scriptFile))
        {
            Match m = Regex.Match(File.ReadAllText(scriptFile), @"\$script:SnowflakeSha256 = '([0-9a-f]{64})'");
            Assert.True(m.Success);
            Assert.Equal(SnowflakeOperations.PinnedExeSha256, m.Groups[1].Value);
        }
    }
}
