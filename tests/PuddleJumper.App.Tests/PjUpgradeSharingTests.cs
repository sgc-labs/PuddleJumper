// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PjPack;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// As docs\packaging-puddle-jumper.md says (section "An upgrade and the sharing program"): the setup program's own last step updates the sharing program, and nothing else does.
/// A pack whose MSI starts the helper in any other way is refused, the app cannot ask for an update at all, and no window, tray or script names one.
/// </summary>
public sealed class PjUpgradeSharingTests
{
    [Theory]
    [InlineData("3154", "--update-for-upgrade", "WIX_UPGRADE_DETECTED", "4100")]   // as the system, after the new files are in place: an update of sharing that is not the one held to its shape (InstallReady)
    [InlineData("3154", "--update-for-upgrade", "NOT REMOVE", "6500")]   // at every install
    [InlineData("1042", "--update-for-upgrade", "WIX_UPGRADE_DETECTED", "4100")]   // as the person who installs
    [InlineData("18", "--pipe x --op snowflake-update", "WIX_UPGRADE_DETECTED", "6700")]   // after the install script
    [InlineData("3154", "--remove-for-uninstall", "UPGRADINGPRODUCTCODE", "3460")]   // the removal, for an upgrade
    public void InstallerStartingTheHelperOnUpgradeIsRefused(string type, string target, string condition, string sequence)
    {
        FakeMsi msi = FakeMsi.Real("0.9.1");
        Assert.Empty(MsiProblems(msi));   // the MSI as the pack makes it
        _ = msi.Add("CustomAction", ("Action", "PjUpdateSharing"), ("Type", type), ("Source", UninstallRemoval.HelperKeys(msi).Single()), ("Target", target))
            .Add("InstallExecuteSequence", ("Action", "PjUpdateSharing"), ("Condition", condition), ("Sequence", sequence));
        Assert.Contains("PjUpdateSharing also starts the helper: only PjRemoveSharingOnUninstall and PjReadySharing may.", MsiProblems(msi));
    }

    /// <summary>What the pack's inspection of the MSI inside the setup program finds wrong (the whole of it, not only the part under test).</summary>
    private static List<string> MsiProblems(FakeMsi msi)
    {
        List<string> report = [], problems = [];
        ReleaseInspector.InspectMsi(msi, "0.9.1", report, problems);
        return problems;
    }

    /// <summary>The files that may name the operation or make one: what it is, and the one place that puts sharing right with it (<see cref="SnowflakeInstall"/>).</summary>
    private static readonly string[] MayName = [@"src\PuddleJumper.Core\SnowflakeUpdate.cs", @"src\PuddleJumper.Core\SnowflakeOperations.cs"];

    /// <summary>The folders whose code ships or packs.</summary>
    private static readonly string[] Where = ["src", "tools"];

    /// <summary>The places the operation is named in the code by a source's own text (comments left out, as they may explain it).</summary>
    private static bool Names(string text) => text.Split('\n')
        .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal))
        .Any(l => l.Contains("SnowflakeUpdate.OperationName", StringComparison.Ordinal) || l.Contains("UpdateOperationName", StringComparison.Ordinal)
            || l.Contains("\"snowflake-update", StringComparison.Ordinal) || l.Contains("new SnowflakeUpdate(", StringComparison.Ordinal) || l.Contains("SnowflakeUpdate update = new(", StringComparison.Ordinal));

    /// <summary>Of <paramref name="files"/> (from the repository's root), the ones whose text names the operation and that may not.</summary>
    private static string[] NamingAndNotAllowed(IEnumerable<string> files, Func<string, string> read) =>
        [.. files.Where(f => Names(read(f))).Except(MayName, StringComparer.OrdinalIgnoreCase)];

    [Fact]
    public void OnlyPuttingSharingRightUpdatesTheProgram()
    {
        string[] code = [.. Where.SelectMany(top => Directory.EnumerateFiles(Repo.File(top), "*.*", SearchOption.AllDirectories))
            .Where(f => Path.GetExtension(f) is ".cs" or ".ps1" or ".xaml" or ".csproj" or ".props")
            .Select(f => Path.GetRelativePath(Repo.Root, f))
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))];
        string Read(string f) => File.ReadAllText(Path.Join(Repo.Root, f));
        Assert.Equal(MayName.Order(StringComparer.Ordinal), code.Where(f => Names(Read(f))).Order(StringComparer.Ordinal));   // the look finds the two, so it would find another
        Assert.Equal([], NamingAndNotAllowed(code, Read));
        Assert.DoesNotContain(SnowflakeUpdate.OperationName, SnowflakeOperations.Allowlist(AppContext.BaseDirectory).Keys);   // the app cannot ask the helper for it
    }

    [Fact]
    public void NoWindowTrayOrStartupMayNameIt()
    {
        const string Named = "public partial class W\n{\n    private const string StartedUnasked = PuddleJumper.Core.SnowflakeUpdate.OperationName;\n}\n";
        const string Explained = "// this window never names SnowflakeUpdate.OperationName\n";
        string[] files = [@"src\PuddleJumper.App\SettingsWindow.xaml.cs", @"src\PuddleJumper.App\MainWindow.xaml.cs", @"src\PuddleJumper.App\TrayHost.cs", @"src\PuddleJumper.App\App.xaml.cs"];
        string Read(string f) => f.EndsWith("App.xaml.cs", StringComparison.Ordinal) ? Explained : Named;
        Assert.Equal(files[..3], NamingAndNotAllowed(files, Read));
    }

    [Fact]
    public void DocsSayWhatUpdatesSharingAndWhatALaterReleaseMustKeep()
    {
        string packaging = File.ReadAllText(Repo.File("docs/packaging-puddle-jumper.md"));
        Assert.Contains("### An upgrade and the sharing program", packaging, StringComparison.Ordinal);
        Assert.Contains("an update replaces the sharing program in the same run", packaging, StringComparison.Ordinal);
        Assert.Contains($"| `CustomAction` | `{InstallReady.ActionName}`, type {InstallReady.ActionType}, source the `File` key of `PuddleJumper.Elevated.exe`, target `{InstallReady.ActionTarget}` |", packaging, StringComparison.Ordinal);
        Assert.Contains($"| `InstallExecuteSequence` | `{InstallReady.ActionName}`, condition `{InstallReady.Condition}`, after `InstallFiles` and before `InstallFinalize` |", packaging, StringComparison.Ordinal);
        string helper = File.ReadAllText(Repo.File("docs/elevated-operations.md"));
        Assert.Contains("Two things may start it: the installer, once an install or an update has succeeded", helper, StringComparison.Ordinal);
        Assert.Contains("Puddle Jumper's helper has two ways in without the app at the other end, `" + ElevatedUninstallJob.Argument + "` and `" + ElevatedInstallJob.Argument + "`", helper, StringComparison.Ordinal);
        // what a person is told: the app's page and the IT page
        Assert.Contains("Installing a newer version replaces the sharing program too. Sharing stays on or stopped, with its settings and totals.", File.ReadAllText(Repo.File("src/PuddleJumper.App/README.md")), StringComparison.Ordinal);
        Assert.Contains("It replaces the sharing program too, and keeps settings and totals. If it could not, the update still succeeds, "
            + "and the old program stays until an administrator presses **Update sharing** in the app, or **Start sharing** while it is "
            + "stopped.", File.ReadAllText(Repo.File("docs/for-it-departments.md")), StringComparison.Ordinal);
        // the rule the decision sets for later releases, and the release step that checks it
        Assert.Contains("**The rule it sets for every later release.**", packaging, StringComparison.Ordinal);
        string release = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        Assert.Contains("If `SnowflakeOperations.PinnedExeSha256` is not the previous release's", release, StringComparison.Ordinal);
        Assert.Contains("that sharing which is on stops for a moment during the update", release, StringComparison.Ordinal);
        // the numbers the reasons rest on
        Assert.Equal(30, (int)SnowflakeSetup.StartLimit.TotalSeconds);
        Assert.Equal(15, SnowflakeService.PauseSeconds);   // the pause again after a start, with a program that keeps no stop
    }
}
