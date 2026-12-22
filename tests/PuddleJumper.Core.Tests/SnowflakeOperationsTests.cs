// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core.Tests;

/// <summary>The helper's allowlist, and the one pinned program.</summary>
public sealed class SnowflakeOperationsTests
{
    [Fact]
    public void AllowlistIsTheFiveOperationsUnderCommandLineNames()
    {
        IReadOnlyDictionary<string, IElevatedOperation> all = SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper");
        Assert.Equal(["snowflake-geoip", "snowflake-remove", "snowflake-settings", "snowflake-setup", "snowflake-update"], all.Keys.Order(StringComparer.Ordinal));
        Assert.All(all, p => Assert.Equal(p.Key, p.Value.Name));
        Assert.All(all.Keys, name => Assert.Matches("^[a-z0-9-]{1,40}$", name));   // a name the helper's command line accepts
    }

    private static Dictionary<string, System.Text.Json.JsonElement> Asked(string? mode, string? sid = "S-1-5-21-1-2-3-1001")
    {
        Dictionary<string, System.Text.Json.JsonElement> args = [];
        if (mode is not null) { args[SnowflakeRemove.ModeKey] = System.Text.Json.JsonSerializer.SerializeToElement(mode); }
        if (sid is not null) { args["userSid"] = System.Text.Json.JsonSerializer.SerializeToElement(sid); }
        return args;
    }

    [Fact]
    public void InstallerRemovalMatchesButtonAndWaitsAreBounded()
    {
        Dictionary<string, System.Text.Json.JsonElement> none = [];
        Dictionary<string, System.Text.Json.JsonElement> own = Asked(nameof(SnowflakeRemoveMode.PersonRemovingTheirOwn));
        Dictionary<string, System.Text.Json.JsonElement> everyone = Asked(nameof(SnowflakeRemoveMode.AdministratorRemovingForEveryone));
        IElevatedOperation button = SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper")[SnowflakeRemove.OperationName];
        IElevatedOperation installers = Make(SnowflakeOperations.UninstallRemoval);
        Assert.Equal(button.Name, installers.Name);
        Assert.IsType<SnowflakeRemove>(installers);
        // the same steps, the same parts that cannot be put back, in all three; only the check says whose sharing it is
        foreach (IReadOnlyList<ElevatedStep> plan in new[] { button.Plan(everyone), installers.Plan(none) })
        {
            Assert.Equal(button.Plan(own).Select(s => s.Say).Skip(1), plan.Select(s => s.Say).Skip(1));
            Assert.Equal(button.Plan(own).Select(s => s.Irreversible), plan.Select(s => s.Irreversible));
        }
        Assert.Equal("Checking that this is yours to remove", button.Plan(own)[0].Say);
        Assert.Equal("Checking your computer", button.Plan(everyone)[0].Say);
        Assert.Equal("Checking your computer", installers.Plan(none)[0].Say);
        Assert.Equal(TimeSpan.FromSeconds(35), SnowflakeOperations.UninstallRemoval.Waits);
        Assert.True(SnowflakeOperations.UninstallRemoval.Whole < TimeSpan.FromMinutes(1));
        // the job's one wait reaches both seams that wait (the service's stop and the folder's delete): read from the source, because the seams are the real ones
        string source = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Core", "SnowflakeOperations.cs"));
        Assert.Contains("delay => MakeRemove(new WindowsServiceManager(), new RegistryEventSources(), new ProxyFolder(delay), new WindowsSpeedLimits(), new WindowsHomeNetworkBlocks(), delay, byTheInstaller: true)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePipesRemovalNamesItsModeAndTheInstallersCannotBeAskedFor()
    {
        SnowflakeRemove button = Assert.IsType<SnowflakeRemove>(SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper")[SnowflakeRemove.OperationName]);
        SnowflakeRemove installers = Assert.IsType<SnowflakeRemove>(Make(SnowflakeOperations.UninstallRemoval));
        Assert.False(button.ByTheInstaller);
        Assert.True(installers.ByTheInstaller);
        _ = button.Plan(Asked(nameof(SnowflakeRemoveMode.PersonRemovingTheirOwn)));
        _ = button.Plan(Asked(nameof(SnowflakeRemoveMode.AdministratorRemovingForEveryone)));
        // no default: a request with no mode, an unknown one, the installer's, or no account is refused before any step
        _ = Assert.ThrowsAny<ArgumentException>(() => button.Plan(Asked(null)));
        _ = Assert.ThrowsAny<ArgumentException>(() => button.Plan(Asked("Everyone")));
        _ = Assert.ThrowsAny<ArgumentException>(() => button.Plan(Asked("personremovingtheirown")));
        _ = Assert.ThrowsAny<ArgumentException>(() => button.Plan(Asked(nameof(SnowflakeRemoveMode.InstallerRemovingTheApp))));
        _ = Assert.ThrowsAny<ArgumentException>(() => button.Plan(Asked(nameof(SnowflakeRemoveMode.AdministratorRemovingForEveryone), sid: null)));
        _ = Assert.ThrowsAny<ArgumentException>(() => button.Plan(new Dictionary<string, System.Text.Json.JsonElement>()));
        Dictionary<string, System.Text.Json.JsonElement> number = Asked(null);
        number[SnowflakeRemove.ModeKey] = System.Text.Json.JsonSerializer.SerializeToElement(1);
        _ = Assert.ThrowsAny<ArgumentException>(() => button.Plan(number));   // the enum's number for a mode is not its name
        // and the installer's takes nothing, so it cannot be asked for as anyone's
        _ = Assert.ThrowsAny<ArgumentException>(() => installers.Plan(Asked(nameof(SnowflakeRemoveMode.PersonRemovingTheirOwn))));
        // made in one place, the uninstall job, and nothing on the pipe's allowlist is it
        Assert.DoesNotContain(SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper").Values, op => op is SnowflakeRemove { ByTheInstaller: true });
        string source = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Core", "SnowflakeOperations.cs"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(source, "MakeRemove[(].*byTheInstaller: true"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(source, "PutSharingRight[(].*byTheInstaller: true"));   // the install job, the other one the installer has
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(source, "byTheInstaller: true"));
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
        Assert.Equal(["StartAtSignIn", "CheckForNewVersions", "VersionSeen"], personal.Names);
        // the app writes nothing else there: each place that names the key takes the name of its value from the same list
        string[] naming = [.. Directory.EnumerateFiles(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App"), "*.cs").Where(f => File.ReadAllText(f).Contains("SnowflakeOperations.PersonalKeyPath", StringComparison.Ordinal)).Select(f => Path.GetFileName(f)!)];
        Assert.Equal(["ReleaseCheck.cs"], naming);
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App"), "*.cs"), f => File.ReadAllText(f).Contains("@\"Software\\SGC Labs\\", StringComparison.Ordinal));
        // and setup, which cannot use this project, writes the same names for the two choices it offers (VersionSeen is the app's alone)
        string setup = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Setup", "SetupWording.cs"));
        Assert.Equal(2, setup.Split("Key = @\"" + personal.KeyPath + "\"").Length - 1);
        Assert.DoesNotContain("\"" + SnowflakeOperations.VersionSeenName + "\"", setup, StringComparison.Ordinal);
        Assert.All(personal.Names.Where(n => n != SnowflakeOperations.VersionSeenName), n => Assert.Contains("\"" + n + "\"", setup, StringComparison.Ordinal));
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
