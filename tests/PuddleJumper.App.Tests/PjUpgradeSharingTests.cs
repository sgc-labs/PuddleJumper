// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.IO.Compression;
using PjPack;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The decision of issue sgc-labs/Chappaai#233 (docs\packaging-puddle-jumper.md, "An upgrade and the sharing program"): an upgrade of the app never updates the sharing program
/// already set up; a person does, with a button that asks first. A pack whose MSI starts the helper for an upgrade is refused, and nothing but Settings
/// asks for the operation (the main window joins it with sgc-labs/Chappaai#289 and its own window test).
/// </summary>
public sealed class PjUpgradeSharingTests : IDisposable
{
    private readonly string _scratch = Path.Combine(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);   // its own folder, as the other classes have

    public PjUpgradeSharingTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>A release folder a pack could be, so the whole inspection is run and not only the part under test.</summary>
    private string Release()
    {
        using (ZipArchive zip = ZipFile.Open(Path.Combine(_scratch, PackFacts.PackageName("0.9.1")), ZipArchiveMode.Create))
        {
            foreach (string file in PackFacts.LayoutFiles.Append("Squirrel.exe"))
            {
                using StreamWriter w = new(zip.CreateEntry("lib/app/" + file.Replace('\\', '/')).Open());
                w.Write("x");
            }
            using StreamWriter nuspec = new(zip.CreateEntry("PuddleJumper.nuspec").Open());
            nuspec.Write("<package><metadata><id>PuddleJumper</id><version>0.9.1</version><mainExe>PuddleJumper.App.exe</mainExe><rid>win-x64</rid><shortcutLocations>StartMenuRoot</shortcutLocations></metadata></package>");
        }
        File.WriteAllText(Path.Combine(_scratch, PackFacts.MsiName("0.9.1")), "an MSI");
        return _scratch;
    }

    [Theory]
    [InlineData("3154", "--update-for-upgrade", "WIX_UPGRADE_DETECTED", "4100")]   // as the system, after the new files are in place: the installer updating sharing without asking
    [InlineData("3154", "--update-for-upgrade", "NOT REMOVE", "6500")]   // at every install
    [InlineData("1042", "--update-for-upgrade", "WIX_UPGRADE_DETECTED", "4100")]   // as the person who installs
    [InlineData("18", "--pipe x --op snowflake-update", "WIX_UPGRADE_DETECTED", "6700")]   // after the install script
    [InlineData("3154", "--remove-for-uninstall", "UPGRADINGPRODUCTCODE", "3460")]   // the removal, for an upgrade
    public void APackWhoseInstallerStartsTheHelperForAnUpgradeIsRefused(string type, string target, string condition, string sequence)
    {
        string release = Release();
        FakeMsi msi = FakeMsi.Real("0.9.1");
        Assert.Empty(ReleaseInspector.Inspect(release, "0.9.1", FakeMsi.RepoArt, _ => msi).Problems);   // the pack as it is made
        _ = msi.Add("CustomAction", ("Action", "PjUpdateSharing"), ("Type", type), ("Source", UninstallRemoval.HelperKeys(msi).Single()), ("Target", target))
            .Add("InstallExecuteSequence", ("Action", "PjUpdateSharing"), ("Condition", condition), ("Sequence", sequence));
        string problem = Assert.Single(ReleaseInspector.Inspect(release, "0.9.1", FakeMsi.RepoArt, _ => msi).Problems);
        Assert.Equal("PjUpdateSharing also starts the helper: only PjRemoveSharingOnUninstall may.", problem);
    }

    /// <summary>
    /// The files that may name the operation: what it is (its name, the operation, the allowlist) and Settings, where a person presses a button and is asked first
    /// (<c>SettingsWindowReviewTests</c> holds that) and the main window (sgc-labs/Chappaai#289), whose button asks first too and whose window test holds that.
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
        // the main window names it since sgc-labs/Chappaai#289, together with a window test: opening the window runs no helper, its button asks first, and "Not now" runs nothing; the tray and the startup never may
        const string Unasked = "public partial class W\n{\n    private const string StartedUnaskedAtOpen = PuddleJumper.Core.SnowflakeUpdate.OperationName;\n}\n";
        const string Explained = "// this window never names SnowflakeUpdate.OperationName\n";
        string[] files = [@"src\PuddleJumper.App\SettingsWindow.xaml.cs", @"src\PuddleJumper.App\MainWindow.xaml.cs", @"src\PuddleJumper.App\TrayHost.cs", @"src\PuddleJumper.App\App.xaml.cs"];
        string Read(string f) => f.EndsWith("App.xaml.cs", StringComparison.Ordinal) ? Explained : Unasked;
        Assert.Equal([@"src\PuddleJumper.App\TrayHost.cs"], NamingAndNotAllowed(files, Read));
    }

    [Fact]
    public void TheDocumentsSayWhoMayStartItAndWhyTheInstallerDoesNot()
    {
        string packaging = File.ReadAllText(Repo.File("docs/packaging-puddle-jumper.md"));
        Assert.Contains("### An upgrade and the sharing program (sgc-labs/Chappaai#233)", packaging, StringComparison.Ordinal);
        Assert.Contains("an upgrade of the app never updates the sharing program already set up", packaging, StringComparison.Ordinal);
        string helper = File.ReadAllText(Repo.File("docs/elevated-helper.md"));
        Assert.Contains("Only a person who presses that button and says yes to its question.", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("#233's open question", helper, StringComparison.Ordinal);
        Assert.Contains("the helper's only way in without the app at the other end, `" + ElevatedUninstallJob.Argument + "`", helper, StringComparison.Ordinal);
        // what a person is told: the app's page and the release notes
        Assert.Contains("Installing a newer version of Puddle Jumper does not change the program that shares: the one you had stays in use until you press this button.", File.ReadAllText(Repo.File("src/PuddleJumper.App/README.md")), StringComparison.Ordinal);
        // the rule the decision sets for later releases, and the release step that checks it
        Assert.Contains("**The rule it sets for every later release.**", packaging, StringComparison.Ordinal);
        string release = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        Assert.Contains("If `SnowflakeOperations.PinnedExeSha256` is not the previous release's", release, StringComparison.Ordinal);
        Assert.Contains("only after **Update Snowflake** in Settings is pressed", release, StringComparison.Ordinal);
        Assert.Contains("**Update Snowflake** in Settings puts the newer one in when you press it", File.ReadAllText(Repo.File("docs/release-notes-puddle-jumper-0.9.0.md")), StringComparison.Ordinal);
        // the numbers the reasons rest on
        Assert.Equal(30, (int)SnowflakeSetup.StartLimit.TotalSeconds);
        Assert.Equal(15, SnowflakeService.PauseSeconds);   // the pause again after a start, shared by the update and the country lists (#62)
    }
}
