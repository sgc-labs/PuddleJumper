// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper's own custom action in its MSI, so that uninstalling from Windows' list of apps removes sharing too: what
/// it is, that the WiX source declares it so, and that an MSI without it, or with it changed in any way that matters, fails the pack. WiX's three actions
/// that close an open copy of the app are the only others, held by <see cref="PjAppCloseSourceTests"/> and AppClose.
/// </summary>
public sealed class PjUninstallRemovalTests
{
    private static string HelperKey(FakeMsi msi) => UninstallRemoval.HelperKeys(msi).Single();

    private static IReadOnlyList<string> Problems(FakeMsi msi) => UninstallRemoval.Problems(msi);

    private static readonly string[] PackageFolders = ["SupportFolder", "CurrentFolder", "InstallFolder"];   // the install folder and every folder in it, deepest first

    [Fact]
    public void TheActionIsAnInstalledProgramRunDeferredAsTheSystemThatCannotFailTheRemovalAndTheHelperTakesTheSameArgument()
    {
        Assert.Equal(0x12 | 0x40 | 0x400 | 0x800, UninstallRemoval.ActionType);   // type 18 (an installed exe) + continue on failure + deferred + no impersonation
        Assert.Equal(3154, UninstallRemoval.ActionType);
        Assert.Equal(Sgc.Core.ElevatedUninstallJob.Argument, UninstallRemoval.ActionTarget);   // what the MSI gives is what the helper accepts
        Assert.Equal("REMOVE=\"ALL\" AND NOT UPGRADINGPRODUCTCODE", UninstallRemoval.Condition);
    }

    [Fact]
    public void TheWixSourceDeclaresItSo()
    {
        // what each part of the declaration makes, in the tables the pack checks: FileRef = type 18 with the helper as source, Return="ignore" = 64,
        // Execute="deferred" = 1024, Impersonate="no" = 2048 (WiX's CustomAction element; Windows Installer's custom action types)
        string package = File.ReadAllText(Repo.File("installer/Package.wxs"));
        string action = System.Text.RegularExpressions.Regex.Match(package, "<CustomAction[^>]*Id=\"" + UninstallRemoval.ActionName + "\"[^>]*/>").Value;
        Assert.NotEmpty(action);
        foreach (string part in new[] { "FileRef=\"HelperExe\"", "ExeCommand=\"" + UninstallRemoval.ActionTarget + "\"", "Execute=\"deferred\"", "Impersonate=\"no\"", "Return=\"ignore\"" })
        {
            Assert.Contains(part, action, StringComparison.Ordinal);
        }
        string placed = System.Text.RegularExpressions.Regex.Match(package, "<Custom Action=\"" + UninstallRemoval.ActionName + "\"[^>]*/>").Value;
        Assert.Contains("Before=\"StopServices\"", placed, StringComparison.Ordinal);
        Assert.Contains("Condition=\"REMOVE=&quot;ALL&quot; AND NOT UPGRADINGPRODUCTCODE\"", placed, StringComparison.Ordinal);
    }

    [Fact]
    public void MsiRemovesTheHelperLockButNotItsLog()
    {
        // the MSI's rows match only the files there when the removal's script is written (Microsoft Learn, "RemoveFile table", "RemoveFiles action"), so
        // they remove the lock from an earlier run; the lock the removal's own helper makes, after that, the helper deletes (HelperLockTests in the library).
        // The log is never named: an update runs the removal of the version before (MajorUpgrade, afterInstallInitialize), and the log is kept through an
        // update; the helper of a complete removal deletes it. The built MSI is held to the same by PjSupportLogKeptTests.
        System.Xml.Linq.XNamespace wix = "http://wixtoolset.org/schemas/v4/wxs";
        System.Xml.Linq.XDocument package = System.Xml.Linq.XDocument.Load(Repo.File("installer/Package.wxs"));
        System.Xml.Linq.XElement folder = Assert.Single(package.Descendants(wix + "Directory"), d => (string?)d.Attribute("Id") == "SupportFolder");
        Assert.Equal(Sgc.Core.SupportLogStore.FolderName, (string?)folder.Attribute("Name"));   // the folder the helper keeps its lock and log in

        // in the helper's own folder: the one its program is installed in
        System.Xml.Linq.XElement parent = folder.Parent!;
        Assert.Equal("CurrentFolder", (string?)parent.Attribute("Id"));
        Assert.Contains(parent.Elements(wix + "Component").SelectMany(c => c.Elements(wix + "File")), f => (string?)f.Attribute("Id") == "HelperExe");

        System.Xml.Linq.XElement component = Assert.Single(folder.Elements(wix + "Component"));
        System.Xml.Linq.XElement files = Assert.Single(component.Elements(wix + "RemoveFile"));
        Assert.Equal(Sgc.Core.HelperLock.FileName, (string?)files.Attribute("Name"));   // the lock by name: no wildcard, so never the log or its guard
        Assert.Equal("uninstall", (string?)files.Attribute("On"));
        Assert.Null(files.Attribute("Directory"));   // the folder it sits in
        System.Xml.Linq.XElement removeFolder = component.Elements(wix + "RemoveFolder").First();   // the support folder itself, first (the next test has the rest)
        Assert.Equal("uninstall", (string?)removeFolder.Attribute("On"));
        Assert.Null(removeFolder.Attribute("Directory"));
    }

    [Fact]
    public void EachInstallFolderHasARemovalRowDeepestFirst()
    {
        // in the VM's removal log, current stayed (and so the install folder) once the helper had made current\support: the app's files went while
        // support was still in current, and only support had a row. Every folder the package names from the install folder down has a RemoveFolder row
        // for a complete removal, which takes a folder only when it is empty (Microsoft Learn, "RemoveFile table": a null FileName), so nothing a person
        // put there goes. They sit together in SupportCleanup, deepest first in the source and by key (the order the table is read in is not documented).
        // A folder that comes only with the app's own files (Files Include, such as current\snowflake) has no Directory element to name: Windows
        // Installer takes it with its last file, and the same VM removals, after a helper run, left no such folder.
        System.Xml.Linq.XNamespace wix = "http://wixtoolset.org/schemas/v4/wxs";
        System.Xml.Linq.XDocument package = System.Xml.Linq.XDocument.Load(Repo.File("installer/Package.wxs"));
        System.Xml.Linq.XElement install = Assert.Single(package.Descendants(wix + "Directory"), d => (string?)d.Attribute("Id") == "InstallFolder");
        Assert.Equal("PuddleJumper", (string?)install.Attribute("Name"));
        Assert.Equal("ProgramFiles64Folder", (string?)install.Parent!.Attribute("Id"));

        // the folders, each listed after every folder inside it
        List<string> deepestFirst = install.DescendantsAndSelf(wix + "Directory").OrderByDescending(d => d.Ancestors(wix + "Directory").Count()).Select(d => (string)d.Attribute("Id")!).ToList();
        Assert.Equal(PackageFolders, deepestFirst);

        System.Xml.Linq.XElement component = Assert.Single(package.Descendants(wix + "Component"), c => (string?)c.Attribute("Id") == "SupportCleanup");
        string componentFolder = (string)component.Parent!.Attribute("Id")!;
        List<System.Xml.Linq.XElement> rows = component.Elements(wix + "RemoveFolder").ToList();
        List<string> removed = rows.Select(r => (string?)r.Attribute("Directory") ?? componentFolder).ToList();
        Assert.Equal(deepestFirst, removed);   // one row for each, in that order
        Assert.All(rows, r => Assert.Equal("uninstall", (string?)r.Attribute("On")));
        Assert.All(rows, r => Assert.Null(r.Attribute("Property")));   // a named folder of the package, never a path from outside it
        List<string> keys = rows.Select(r => (string)r.Attribute("Id")!).ToList();
        Assert.Equal(keys.OrderBy(k => k, StringComparer.Ordinal), keys);

        // nothing else in the package removes a folder or a file, so no row reaches past the install folder
        Assert.Equal(rows, package.Descendants(wix + "RemoveFolder"));
        Assert.Equal(component.Elements(wix + "RemoveFile"), package.Descendants(wix + "RemoveFile"));
        Assert.All(package.Descendants(wix + "RemoveFile"), f => Assert.Null(f.Attribute("Directory")));
        // no RemoveFolderEx or other extension element: the one from an extension is WiX's closing of an open copy of the app, which removes nothing
        System.Xml.Linq.XNamespace util = "http://wixtoolset.org/schemas/v4/wxs/util";
        Assert.Equal(new[] { util + "CloseApplication", util + "CloseApplication" }, package.Descendants().Where(e => e.Name.Namespace != wix).Select(e => e.Name));
    }

    [Fact]
    public void AnMsiWithoutTheActionFailsThePack()
    {
        FakeMsi without = FakeMsi.Real().Without("CustomAction", "Action", UninstallRemoval.ActionName).Without("InstallExecuteSequence", "Action", UninstallRemoval.ActionName);
        Assert.Contains(Problems(without), p => p.Contains("no PjRemoveSharingOnUninstall", StringComparison.Ordinal) && p.Contains("leave the proxy's folder and rules", StringComparison.Ordinal));
        Assert.Contains(Problems(without), p => p.Contains("not in the InstallExecuteSequence", StringComparison.Ordinal));
        Assert.Empty(Problems(FakeMsi.Real()));
    }

    [Theory]
    [InlineData("Type", "1089")]   // as the person
    [InlineData("Type", "3090")]   // without "continue whatever it returns" (3154 - 64): a failure would fail the removal
    [InlineData("Type", "1106")]   // impersonated: it would run as the person, with no administrator rights
    [InlineData("Type", "2130")]   // not deferred (18 + 64 + 2048): it would run before the install script
    [InlineData("Source", "kSomethingElse")]
    [InlineData("Target", "--remove-for-uninstall --extra")]
    [InlineData("Target", "")]
    public void AnyChangeToTheActionItselfIsAProblem(string column, string value) =>
        Assert.NotEmpty(Problems(FakeMsi.Real().Set("CustomAction", "Action", UninstallRemoval.ActionName, column, value)));

    [Theory]
    [InlineData("REMOVE=\"ALL\"")]   // an upgrade would run it: every upgrade would delete a working proxy
    [InlineData("NOT UPGRADINGPRODUCTCODE")]   // a repair, even an install, would run it
    [InlineData("REMOVE=\"ALL\" OR NOT UPGRADINGPRODUCTCODE")]
    [InlineData("(REMOVE=\"ALL\") AND NOT UPGRADINGPRODUCTCODE")]
    [InlineData("")]
    [InlineData("NOT REMOVE")]
    public void AnyConditionButTheExactOneIsAProblem(string condition) =>
        Assert.Contains(Problems(FakeMsi.Real().Set("InstallExecuteSequence", "Action", UninstallRemoval.ActionName, "Condition", condition)),
            p => p.Contains("an upgrade or a repair could remove the proxy", StringComparison.Ordinal));

    [Theory]
    [InlineData("1450")]   // before InstallInitialize: not in the install script at all
    [InlineData("1500")]
    [InlineData("3500")]   // not before RemoveFiles
    [InlineData("3600")]   // after the files are gone
    [InlineData("4003")]
    [InlineData("x")]
    public void PlaceOutsideInstallInitializeToRemoveFilesIsAProblem(string sequence) =>
        Assert.Contains(Problems(FakeMsi.Real().Set("InstallExecuteSequence", "Action", UninstallRemoval.ActionName, "Sequence", sequence)),
            p => p.Contains("sequence", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void ADifferentActionThatAlsoStartsTheHelperIsAProblem()
    {
        FakeMsi msi = FakeMsi.Real();
        _ = msi.Add("CustomAction", ("Action", "StartTheHelper"), ("Type", "18"), ("Source", HelperKey(msi)), ("Target", "--anything"));
        Assert.Contains(Problems(msi), p => p.Contains("StartTheHelper also starts the helper", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("[%TEMP]\\x", 51)]
    [InlineData("[LocalAppDataFolder]x", 51)]
    [InlineData("[AppDataFolder]x", 51)]
    [InlineData("[%USERPROFILE]", 51)]
    [InlineData("[PersonalFolder]x", 51)]
    [InlineData("[OriginalDatabase]", 51)]
    [InlineData("[%ANYTHING]\\x", 51)]
    [InlineData("[TempFolder]x", 51 + 64)]   // a setter with a flag (continue on error) is still a setter
    [InlineData("[TempFolder]x", 51 + 256)]
    public void AnySystemActionGivenAPersonsFolderIsAProblem(string target, int setterType)
    {
        FakeMsi msi = FakeMsi.Real()
            .Add("CustomAction", ("Action", "SetOther"), ("Type", setterType.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("Source", "OtherDeferred"), ("Target", target))
            .Add("CustomAction", ("Action", "OtherDeferred"), ("Type", (1 + 1024 + 2048).ToString(System.Globalization.CultureInfo.InvariantCulture)), ("Source", "SomeDll"), ("Target", "Other"));
        Assert.Contains(Problems(msi), p => p.StartsWith("SetOther gives OtherDeferred, which runs as the system", StringComparison.Ordinal));
        _ = msi.Set("CustomAction", "Action", "OtherDeferred", "Type", (1 + 1024).ToString(System.Globalization.CultureInfo.InvariantCulture));   // impersonated: the person's own rights
        Assert.Empty(Problems(msi));
    }
}

/// <summary>
/// The built MSI's RemoveFile and Directory tables, held so that an update keeps the helper's support log: an update runs
/// the removal of the version before, which deletes every file its RemoveFile rows match, so the only file named is the helper's lock. The helper's own
/// removal of the log runs only on a complete removal, never in an upgrade (UPGRADINGPRODUCTCODE), held by <see cref="PjUninstallRemovalTests"/>.
/// </summary>
public sealed class PjSupportLogKeptTests
{
    private static IReadOnlyList<string> Problems(FakeMsi msi) => SupportLogKept.Problems(msi);

    [Fact]
    public void TheNamesAreTheOnesTheHelperUses()
    {
        Assert.Equal(Sgc.Core.HelperLock.FileName, SupportLogKept.LockName);
        Assert.Equal(Sgc.Core.SupportLogStore.FolderName, SupportLogKept.FolderName);
        Assert.NotEqual(Sgc.Core.SupportLogStore.FileName, SupportLogKept.LockName);
        Assert.NotEqual(Sgc.Core.SupportLogStore.GuardName, SupportLogKept.LockName);
    }

    [Fact]
    public void TheRealMsiRemovesOnlyTheLockAndEmptyFolders() => Assert.Empty(Problems(FakeMsi.Real()));

    [Fact]
    public void BothChecksTogetherHoldTheLogThroughAnUpdate()
    {
        // the two halves: no RemoveFile row matches the log, and the helper that deletes it is never started by an upgrade
        Assert.Empty(Problems(FakeMsi.Real()));
        Assert.Empty(UninstallRemoval.Problems(FakeMsi.Real()));
        Assert.Contains("NOT UPGRADINGPRODUCTCODE", UninstallRemoval.Condition, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ofl51zyp|*")]   // the row before #135's fix: every file in the folder, the log with it
    [InlineData("*")]
    [InlineData("*.log")]
    [InlineData("helper.*")]
    [InlineData("support.log")]
    [InlineData("abcdefgh|support.log")]
    [InlineData("support.lock")]
    [InlineData("helper.lock.old")]
    [InlineData("HELPER.LOCK")]   // the table's names are matched by Windows Installer, not here: only the exact name passes
    public void AnyOtherNameForTheFileRowIsAProblem(string name) =>
        Assert.Contains(Problems(FakeMsi.Real().Set("RemoveFile", "FileKey", "Clean1SupportFiles", "FileName", name)),
            p => p.Contains("Clean1SupportFiles", StringComparison.Ordinal) && p.Contains("support log would go with every update", StringComparison.Ordinal));

    [Fact]
    public void ASecondFileRowIsAProblemEvenBesideTheLock()
    {
        FakeMsi msi = FakeMsi.Real().Add("RemoveFile", ("FileKey", "Clean0Log"), ("Component_", "SupportCleanup"), ("FileName", "abcdefgh|support.log"), ("DirProperty", "SupportFolder"), ("InstallMode", "2"));
        Assert.Contains(Problems(msi), p => p.Contains("Clean0Log removes support.log", StringComparison.Ordinal));
    }

    [Fact]
    public void ASecondLockRowOrNoneIsAProblem()
    {
        FakeMsi twice = FakeMsi.Real().Add("RemoveFile", ("FileKey", "Clean0Lock"), ("Component_", "SupportCleanup"), ("FileName", "helper.lock"), ("DirProperty", "SupportFolder"), ("InstallMode", "2"));
        Assert.Contains(Problems(twice), p => p.StartsWith("The MSI has 2 RemoveFile rows for helper.lock", StringComparison.Ordinal));
        FakeMsi none = FakeMsi.Real().Without("RemoveFile", "FileKey", "Clean1SupportFiles");
        Assert.Contains(Problems(none), p => p.StartsWith("The MSI has 0 RemoveFile rows for helper.lock", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("CurrentFolder")]
    [InlineData("InstallFolder")]
    [InlineData("")]
    public void TheLockRowInAnotherFolderIsAProblem(string folder) =>
        Assert.NotEmpty(Problems(FakeMsi.Real().Set("RemoveFile", "FileKey", "Clean1SupportFiles", "DirProperty", folder)));

    [Theory]
    [InlineData("Clean1SupportFiles", "1")]   // on install: an update's install of the new version would remove it too
    [InlineData("Clean1SupportFiles", "3")]
    [InlineData("Clean1SupportFiles", "")]
    [InlineData("Clean2SupportFolder", "3")]
    [InlineData("Clean4InstallFolder", "1")]
    public void ARowThatAlsoRunsOnInstallIsAProblem(string key, string mode) =>
        Assert.Contains(Problems(FakeMsi.Real().Set("RemoveFile", "FileKey", key, "InstallMode", mode)),
            p => p.Contains(key + " has InstallMode", StringComparison.Ordinal));

    [Theory]
    [InlineData("Directory_Parent", "InstallFolder")]
    [InlineData("DefaultDir", "logs")]
    [InlineData("DefaultDir", "abcdefgh|supports")]
    public void TheSupportFolderMovedOrRenamedIsAProblem(string column, string value) =>
        Assert.Contains(Problems(FakeMsi.Real().Set("Directory", "Directory", "SupportFolder", column, value)),
            p => p.Contains("where the helper keeps its lock and log", StringComparison.Ordinal));

    [Fact]
    public void AnMsiWithoutTheRowsOrTheFolderFailsClosed()
    {
        FakeMsi msi = FakeMsi.Real().Without("Directory", "Directory", "SupportFolder");
        foreach (string key in new[] { "Clean1SupportFiles", "Clean2SupportFolder", "Clean3CurrentFolder", "Clean4InstallFolder" }) { _ = msi.Without("RemoveFile", "FileKey", key); }
        IReadOnlyList<string> problems = Problems(msi);
        Assert.Contains(problems, p => p.Contains("where the helper keeps its lock and log", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("The MSI has 0 RemoveFile rows", StringComparison.Ordinal));
    }
}

/// <summary>
/// The WiX source of the closing of an open copy of the app (installer\Package.wxs), held to the design before any MSI is built: the push check does
/// not build one, and AppClose checks only a built MSI. Its five attributes, and the line that moves WiX's action to after RemoveExistingProducts (WiX's
/// default, before InstallFiles, would come after RemoveFiles), every time.
/// </summary>
public sealed class PjAppCloseSourceTests
{
    [Fact]
    public void CloseApplicationAttributesAndPlacementAreExact()
    {
        System.Xml.Linq.XNamespace wix = "http://wixtoolset.org/schemas/v4/wxs";
        System.Xml.Linq.XNamespace util = "http://wixtoolset.org/schemas/v4/wxs/util";
        System.Xml.Linq.XDocument package = System.Xml.Linq.XDocument.Load(Repo.File("installer/Package.wxs"));
        System.Xml.Linq.XElement[] rows = [.. package.Descendants(util + "CloseApplication")];
        Assert.Equal(2, rows.Length);
        Dictionary<string, string> attributes = rows[0].Attributes().Where(a => a.Name.LocalName != "Id").ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal);
        Assert.Equal(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Target"] = AppClose.Target, ["EndSessionMessage"] = "yes", ["RebootPrompt"] = "no", ["TerminateProcess"] = AppClose.TerminateExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Timeout"] = (AppClose.TimeoutMilliseconds / 1000).ToString(System.Globalization.CultureInfo.InvariantCulture), ["Sequence"] = "1",
        }, attributes);   // nothing else: no Condition, no CloseMessage, no ElevatedCloseMessage, no PromptToContinue
        Assert.Equal(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Target"] = AppClose.Target, ["ElevatedEndSessionMessage"] = "yes", ["RebootPrompt"] = "no",
            ["Timeout"] = (AppClose.WaitMilliseconds / 1000).ToString(System.Globalization.CultureInfo.InvariantCulture), ["Sequence"] = "2",
        }, rows[1].Attributes().Where(a => a.Name.LocalName != "Id").ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal));   // it only waits: no TerminateProcess

        System.Xml.Linq.XElement placed = Assert.Single(package.Descendants(wix + "Custom"), c => ((string?)c.Attribute("Action") ?? "").Contains("Wix4CloseApplications", StringComparison.Ordinal));
        Assert.Equal("override Wix4CloseApplications_$(sys.BUILDARCHSHORT)", (string?)placed.Attribute("Action"));
        Assert.Equal("RemoveExistingProducts", (string?)placed.Attribute("After"));
        Assert.Equal(["Action", "After"], placed.Attributes().Select(a => a.Name.LocalName));   // no Condition, no Before, no Sequence
    }
}
