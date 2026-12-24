// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core.Tests;

/// <summary>The helper's allowlist, and the one pinned program.</summary>
public sealed class SnowflakeOperationsTests
{
    [Fact]
    public void AllowlistIsTheThreeOperationsUnderCommandLineNames()
    {
        IReadOnlyDictionary<string, IElevatedOperation> all = SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper");
        Assert.Equal(["snowflake-geoip", "snowflake-install", "snowflake-settings"], all.Keys.Order(StringComparer.Ordinal));
        Assert.All(all, p => Assert.Equal(p.Key, p.Value.Name));
        Assert.All(all.Keys, name => Assert.Matches("^[a-z0-9-]{1,40}$", name));   // a name the helper's command line accepts
    }

    [Fact]
    public void RemovalIsTheInstallersAloneAndItsWaitsAreBounded()
    {
        SnowflakeRemove installers = Assert.IsType<SnowflakeRemove>(Make(SnowflakeOperations.UninstallRemoval));
        Assert.Equal("Checking your computer", installers.Plan(new Dictionary<string, System.Text.Json.JsonElement>())[0].Say);
        Assert.DoesNotContain(SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper").Values, op => op is SnowflakeRemove or SnowflakeSetup or SnowflakeUpdate);   // nothing on the pipe takes sharing away, or makes or replaces it by itself
        Assert.Equal(TimeSpan.FromSeconds(35), SnowflakeOperations.UninstallRemoval.Waits);
        Assert.True(SnowflakeOperations.UninstallRemoval.Whole < TimeSpan.FromMinutes(1));
        // the job's one wait reaches both seams that wait (the service's stop and the folder's delete): read from the source, because the seams are the real ones
        string source = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Core", "SnowflakeOperations.cs"));
        Assert.Contains("delay => new SnowflakeRemove(new WindowsServiceManager(), new RegistryEventSources(), new ProxyFolder(delay), SnowflakeProxy.RootPath, delay: delay,", source, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(source, "new SnowflakeRemove[(]"));
        Assert.Single(Regex.Matches(source, "byTheInstaller: true"));   // the install job, the other one the installer has
    }

    private static IElevatedOperation Make(ElevatedUninstallJob job)
    {
        System.Reflection.MethodInfo make = typeof(ElevatedUninstallJob).GetMethod("Operation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        return (IElevatedOperation)make.Invoke(job, [new UninstallDeadline(TimeSpan.FromSeconds(35))])!;
    }

    [Fact]
    public void InstallerRemovalClearsTheAppsStartValue()
    {
        Assert.Equal("PuddleJumper", SnowflakeOperations.StartEntryName);   // the name 0.9.x already wrote into people's Run keys: a new name would strand theirs
        Assert.Equal(SnowflakeOperations.StartEntryName, SnowflakeOperations.UninstallRemoval.StartEntry);
        string app = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App", "App.xaml.cs"));
        Assert.Contains("StartWithWindows startup = new(SnowflakeOperations.StartEntryName);", app, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(app, @"new StartWithWindows\(|StartWithWindows \w+ = new\("));   // the one switch the app makes
        string settings = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App", "SignInStart.cs"));
        Assert.Contains("StartWithWindows Entry => new(SnowflakeOperations.StartEntryName);", settings, StringComparison.Ordinal);   // Settings' switch writes the same value
    }

    [Fact]
    public void InstallerRemovalClearsEveryPersonalChoice()
    {
        PersonalValues personal = Assert.IsType<PersonalValues>(SnowflakeOperations.UninstallRemoval.Personal);
        Assert.Equal(@"Software\SGC Labs\Puddle Jumper", personal.KeyPath);   // once released, a new name would strand what people have
        Assert.Equal(["StartAtSignIn", "CheckForNewVersions", "VersionSeen", "StartedSharing", "Theme", "KeepOnTop"], personal.Names);
        // the app writes nothing else there: each place that names the key takes the name of its value from the same list
        string[] naming = [.. Directory.EnumerateFiles(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App"), "*.cs").Where(f => File.ReadAllText(f).Contains("SnowflakeOperations.PersonalKeyPath", StringComparison.Ordinal)).Select(f => Path.GetFileName(f)!)];
        Assert.Equal(["ReleaseCheck.cs", "SharedBefore.cs", "WindowChoice.cs"], naming.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App"), "*.cs"), f => File.ReadAllText(f).Contains("@\"Software\\SGC Labs\\", StringComparison.Ordinal));
        // and setup, which cannot use this project, writes the same names for the two it offers
        string setup = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Setup", "SetupWording.cs"));
        Assert.Equal(2, setup.Split("Key = @\"" + personal.KeyPath + "\"").Length - 1);
        Assert.DoesNotContain("\"" + SnowflakeOperations.VersionSeenName + "\"", setup, StringComparison.Ordinal);
        Assert.All(personal.Names.Take(2), n => Assert.Contains("\"" + n + "\"", setup, StringComparison.Ordinal));
    }

    [Fact]
    public void HelperMainOnlyAddsTheInstallersJob()
    {
        string program = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Elevated", "Program.cs"));
        Assert.Contains("ElevatedEntry.RunAsync(args, SnowflakeOperations.Allowlist, \"PuddleJumper.App.exe\", SnowflakeOperations.UninstallRemoval, SnowflakeOperations.InstallReady)", program, StringComparison.Ordinal);
        Assert.Equal("--remove-for-uninstall", ElevatedUninstallJob.Argument);
        Assert.Equal("--ready-for-install", ElevatedInstallJob.Argument);
    }

    [Fact]
    public void TheInstallersRunIsMadeInOnePlaceAndNothingOnThePipesListIsIt()
    {
        const string folder = @"C:\Program Files\Puddle Jumper";
        Assert.True(SnowflakeOperations.PutSharingRight(folder, byTheInstaller: true).ByTheInstaller);
        Assert.False(SnowflakeOperations.PutSharingRight(folder, byTheInstaller: false).ByTheInstaller);
        Assert.DoesNotContain(SnowflakeOperations.Allowlist(folder).Values, op => op is SnowflakeInstall { ByTheInstaller: true });
    }

    [Fact]
    public void ProgramIsFoundInSnowflakeFolderBesideApp()
    {
        Assert.Equal(@"C:\Program Files\Puddle Jumper\snowflake\sgc-snowflake.exe", SnowflakeOperations.InstalledExePath(@"C:\Program Files\Puddle Jumper"));
    }

    [Fact]
    public void ProxyFolderIsUnderProgramData()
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
