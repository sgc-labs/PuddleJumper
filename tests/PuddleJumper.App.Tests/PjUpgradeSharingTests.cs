// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PjPack;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// As docs\packaging-puddle-jumper.md says (section "An upgrade and the sharing program"): an upgrade of the app never updates the sharing program
/// already set up; a person does, with a button that asks first. A pack whose MSI starts the helper for an upgrade is refused, and nothing but Settings
/// and the main window ask for the operation (the main window has its own window test).
/// </summary>
public sealed class PjUpgradeSharingTests
{
    [Theory]
    [InlineData("3154", "--update-for-upgrade", "WIX_UPGRADE_DETECTED", "4100")]   // as the system, after the new files are in place: the installer updating sharing without asking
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
        Assert.Contains("PjUpdateSharing also starts the helper: only PjRemoveSharingOnUninstall may.", MsiProblems(msi));
    }

    /// <summary>What the pack's inspection of the MSI inside the setup program finds wrong (the whole of it, not only the part under test).</summary>
    private static List<string> MsiProblems(FakeMsi msi)
    {
        List<string> report = [], problems = [];
        ReleaseInspector.InspectMsi(msi, "0.9.1", report, problems);
        return problems;
    }

    /// <summary>
    /// The files that may name the operation: what it is (its name, the operation, the allowlist) and Settings, where a person presses a button and is asked first
    /// (<c>SettingsWindowTests.Update.cs</c> holds that) and the main window, whose button asks first too and whose window test holds that.
    /// </summary>
    private static readonly string[] MayName =
    [
        @"src\Sgc.Core\SupportVocabulary.cs", @"src\PuddleJumper.Core\SnowflakeUpdate.cs", @"src\PuddleJumper.Core\SnowflakeOperations.cs",
        @"src\PuddleJumper.App\SettingsWindow.xaml.cs", @"src\PuddleJumper.App\MainWindow.xaml.cs",
    ];

    /// <summary>The folders whose code ships or packs.</summary>
    private static readonly string[] Where = ["src", "tools"];

    /// <summary>The places the operation is named in the code by a source's own text (comments left out, as they may explain it).</summary>
    private static bool Names(string text) => text.Split('\n')
        .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal))
        .Any(l => l.Contains("SnowflakeUpdate.OperationName", StringComparison.Ordinal) || l.Contains("UpdateOperationName", StringComparison.Ordinal)
            || l.Contains("\"snowflake-update", StringComparison.Ordinal) || l.Contains("new SnowflakeUpdate(", StringComparison.Ordinal));

    /// <summary>Of <paramref name="files"/> (from the repository's root), the ones whose text names the operation and that may not.</summary>
    private static string[] NamingAndNotAllowed(IEnumerable<string> files, Func<string, string> read) =>
        [.. files.Where(f => Names(read(f))).Except(MayName, StringComparer.OrdinalIgnoreCase)];

    [Fact]
    public void NothingButSettingsAsksForTheUpdateOfSharing()
    {
        string[] code = [.. Where.SelectMany(top => Directory.EnumerateFiles(Repo.File(top), "*.*", SearchOption.AllDirectories))
            .Where(f => Path.GetExtension(f) is ".cs" or ".ps1" or ".xaml" or ".csproj" or ".props")
            .Select(f => Path.GetRelativePath(Repo.Root, f))
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))];
        string Read(string f) => File.ReadAllText(Path.Combine(Repo.Root, f));
        Assert.Contains(@"src\PuddleJumper.App\SettingsWindow.xaml.cs", code.Where(f => Names(Read(f))));   // the look finds the button, so it would find another
        Assert.Equal([], NamingAndNotAllowed(code, Read));
    }

    [Fact]
    public void TheTrayAndTheStartupMayNotNameItSoNeitherCanStartItUnasked()
    {
        // the main window names it too, with a window test: opening the window runs no helper, its button asks first, and "Not now" runs nothing; the tray and the startup never may
        const string Unasked = "public partial class W\n{\n    private const string StartedUnaskedAtOpen = PuddleJumper.Core.SnowflakeUpdate.OperationName;\n}\n";
        const string Explained = "// this window never names SnowflakeUpdate.OperationName\n";
        string[] files = [@"src\PuddleJumper.App\SettingsWindow.xaml.cs", @"src\PuddleJumper.App\MainWindow.xaml.cs", @"src\PuddleJumper.App\TrayHost.cs", @"src\PuddleJumper.App\App.xaml.cs"];
        string Read(string f) => f.EndsWith("App.xaml.cs", StringComparison.Ordinal) ? Explained : Unasked;
        Assert.Equal([@"src\PuddleJumper.App\TrayHost.cs"], NamingAndNotAllowed(files, Read));
    }

    [Fact]
    public void DocsSayWhoMayUpdateSharingAndWhyUpgradesDoNot()
    {
        string packaging = File.ReadAllText(Repo.File("docs/packaging-puddle-jumper.md"));
        Assert.Contains("### An upgrade and the sharing program", packaging, StringComparison.Ordinal);
        Assert.Contains("an upgrade of the app never updates the sharing program already set up", packaging, StringComparison.Ordinal);
        string helper = File.ReadAllText(Repo.File("docs/elevated-helper.md"));
        // the helper page is the library's own, word for word, and tells already of the installer getting sharing ready (#278). Until this app does, the packaging page says who may
        Assert.Contains("The person does, with one button.", packaging, StringComparison.Ordinal);
        Assert.DoesNotContain("#233's open question", helper, StringComparison.Ordinal);
        Assert.Contains("two ways in without the app at the other end, `" + ElevatedUninstallJob.Argument + "`", helper, StringComparison.Ordinal);
        // what a person is told: the app's page, the IT page and the release notes
        Assert.Contains("Installing a newer version does not change the sharing program in use. **Update Snowflake…** does", File.ReadAllText(Repo.File("src/PuddleJumper.App/README.md")), StringComparison.Ordinal);
        Assert.Contains("The sharing program already in use does not change until the account that set it up presses **Update Snowflake…**.", File.ReadAllText(Repo.File("docs/for-it-departments.md")), StringComparison.Ordinal);
        // the rule the decision sets for later releases, and the release step that checks it
        Assert.Contains("**The rule it sets for every later release.**", packaging, StringComparison.Ordinal);
        string release = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        Assert.Contains("If `SnowflakeOperations.PinnedExeSha256` is not the previous release's", release, StringComparison.Ordinal);
        Assert.Contains("only after **Update Snowflake…** in Settings is pressed", release, StringComparison.Ordinal);
        Assert.Contains("**Update Snowflake** in Settings puts the newer one in when you press it", File.ReadAllText(Repo.File("docs/release-notes-puddle-jumper-0.9.0.md")), StringComparison.Ordinal);
        // the numbers the reasons rest on
        Assert.Equal(30, (int)SnowflakeSetup.StartLimit.TotalSeconds);
        Assert.Equal(15, SnowflakeService.PauseSeconds);   // the pause again after a start, shared by the update and the country lists
    }
}
