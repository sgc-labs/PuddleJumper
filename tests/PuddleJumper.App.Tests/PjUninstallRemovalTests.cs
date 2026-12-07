// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.IO.Compression;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The one custom action PjPack adds to the MSI vpk makes, so that uninstalling from Windows' list of apps removes sharing too (issue sgc-labs/Chappaai#222): what it is, that it
/// is added exactly once and only to an MSI it fits, that a release without it, or with it changed in any way that matters, fails the pack, and that the file
/// is changed on a copy and replaced only when the copy checks.
/// </summary>
public sealed class PjUninstallRemovalTests : IDisposable
{
    private readonly string _scratch = Path.Combine(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);   // its own folder, as the other classes have

    public PjUninstallRemovalTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string HelperKey(FakeMsi msi) => UninstallRemoval.HelperKeys(msi).Single();

    private static IReadOnlyList<string> Problems(FakeMsi msi) => UninstallRemoval.Problems(msi);

    [Fact]
    public void TheActionIsAnInstalledProgramRunDeferredAsTheSystemThatCannotFailTheRemovalAndTheHelperTakesTheSameArgument()
    {
        Assert.Equal(0x12 | 0x40 | 0x400 | 0x800, UninstallRemoval.ActionType);   // type 18 (an installed exe) + continue on failure + deferred + no impersonation
        Assert.Equal(3154, UninstallRemoval.ActionType);
        Assert.Equal(Sgc.Core.ElevatedUninstallJob.Argument, UninstallRemoval.ActionTarget);   // what PjPack puts in the MSI is what the helper accepts
        Assert.Equal("REMOVE=\"ALL\" AND NOT UPGRADINGPRODUCTCODE", UninstallRemoval.Condition);
        // after InstallInitialize (1500), before RemoveFiles (3500) and InstallFiles (4000), where vpk's own uninstall hook (3498, 3499) used to be
        Assert.InRange(UninstallRemoval.Sequence, 1501, 3497);
    }

    [Fact]
    public void ItIsAddedToAnMsiVpkMadeWithTheFileAsItsSourceTheTypeTheArgumentAndTheConditionInOneTransaction()
    {
        FakeMsi msi = FakeMsi.AsVpkMakesIt();
        Assert.NotEmpty(Problems(msi));   // vpk's own MSI would leave sharing running
        Assert.True(UninstallRemoval.Apply(msi));
        Assert.Equal(1, msi.Commits);
        string[] action = msi.Rows("CustomAction", "Action", "Type", "Source", "Target").Single(r => r[0] == UninstallRemoval.ActionName);
        Assert.Equal([UninstallRemoval.ActionName, "3154", HelperKey(msi), "--remove-for-uninstall"], action);
        Assert.EndsWith("PuddleJumper.Elevated.exe", ReleaseInspector.FileKeys(msi).Single(f => f.Key == action[2]).Path, StringComparison.Ordinal);
        string[] placed = msi.Rows("InstallExecuteSequence", "Action", "Condition", "Sequence").Single(r => r[0] == UninstallRemoval.ActionName);
        Assert.Equal([UninstallRemoval.ActionName, "REMOVE=\"ALL\" AND NOT UPGRADINGPRODUCTCODE", "3450"], placed);
        Assert.Empty(Problems(msi));
    }

    [Fact]
    public void ItTakesVpksInstallAndUninstallHooksOutInTheSameCommitAndLeavesTheCleanUpAndEverythingElse()
    {
        FakeMsi msi = FakeMsi.AsVpkMakesIt();
        string[] hooks = ["SetInstallHookData", "InstallHookDeferred", "SetUninstallHookData", "UninstallHookDeferred"];
        Assert.Equal(hooks, UninstallRemoval.HookActions);
        Assert.All(hooks, h => Assert.Contains(h, msi.Rows("CustomAction", "Action").Select(r => r[0])));
        Assert.All(hooks, h => Assert.Contains(h, msi.Rows("InstallExecuteSequence", "Action").Select(r => r[0])));
        string[] others = [.. msi.Rows("CustomAction", "Action").Select(r => r[0]).Except(hooks).Except(UninstallRemoval.ChannelActions)];
        string[] othersInSequence = [.. msi.Rows("InstallExecuteSequence", "Action").Select(r => r[0]).Except(hooks).Except(UninstallRemoval.ChannelActions)];
        Assert.True(UninstallRemoval.Apply(msi));
        Assert.Equal(1, msi.Commits);
        Assert.All(hooks, h => Assert.DoesNotContain(h, msi.Rows("CustomAction", "Action").Select(r => r[0])));
        Assert.All(hooks, h => Assert.DoesNotContain(h, msi.Rows("InstallExecuteSequence", "Action").Select(r => r[0])));
        Assert.Equal([.. others.Append(UninstallRemoval.ActionName).Order(StringComparer.Ordinal)], msi.Rows("CustomAction", "Action").Select(r => r[0]).Order(StringComparer.Ordinal));   // the clean-up, the folder, the rest stay (and the one action is added)
        Assert.Equal(othersInSequence.Length + 1, msi.Rows("InstallExecuteSequence", "Action").Count);
        Assert.Contains("RustCleanup", msi.Rows("InstallExecuteSequence", "Action").Select(r => r[0]));
        Assert.Empty(Problems(msi));
    }

    [Fact]
    public void AnMsiThatHasTheRemovalActionButStillHasTheHooksIsChangedOnceAndAHookIsAProblemUntilThen()
    {
        FakeMsi msi = FakeMsi.AsVpkMakesIt();
        msi.Insert("CustomAction", ("Action", UninstallRemoval.ActionName), ("Type", UninstallRemoval.ActionType), ("Source", HelperKey(msi)), ("Target", UninstallRemoval.ActionTarget));
        msi.Insert("InstallExecuteSequence", ("Action", UninstallRemoval.ActionName), ("Condition", UninstallRemoval.Condition), ("Sequence", UninstallRemoval.Sequence));
        Assert.Equal(6, Problems(msi).Count(p => p.Contains("is still in the MSI", StringComparison.Ordinal)));   // vpk's four hook rows and its two channel rows (#96)
        Assert.True(UninstallRemoval.Apply(msi));
        Assert.Empty(Problems(msi));
        Assert.False(UninstallRemoval.Apply(msi));
    }

    // #96: vpk's cleanup runs as the system on every complete removal and was given the person's own TEMP, where it deletes velopack_<id>; its channel patch
    // reads the installer's path as the system for a channel Puddle Jumper does not have. The cleanup keeps its other two parts; the channel pair goes.
    [Fact]
    public void NoActionRunningAsTheSystemIsGivenAFolderThePersonDecides()
    {
        FakeMsi msi = FakeMsi.AsVpkMakesIt();
        Assert.Equal(["SetPatchChannelData", "PatchChannelDeferred"], UninstallRemoval.ChannelActions);
        Assert.Equal("[INSTALLFOLDER]\"[RustAppId]", UninstallRemoval.CleanupData);
        string[] found = [.. UninstallRemoval.PersonPathProblems([.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target")])];
        Assert.Equal(2, found.Length);
        Assert.Contains(found, p => p.StartsWith("SetRustCleanupData gives RustCleanup, which runs as the system, [TempFolder]", StringComparison.Ordinal));
        Assert.Contains(found, p => p.StartsWith("SetPatchChannelData gives PatchChannelDeferred, which runs as the system, [OriginalDatabase]", StringComparison.Ordinal));
        Assert.True(UninstallRemoval.Apply(msi));
        Assert.Equal(1, msi.Commits);
        string[][] actions = [.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target")];
        Assert.Equal(["SetRustCleanupData", "51", "RustCleanup", "[INSTALLFOLDER]\"[RustAppId]"], actions.Single(a => a[0] == "SetRustCleanupData"));
        Assert.Contains(actions, a => a[0] == "RustCleanup");   // the cleanup still clears the install folder
        Assert.All(UninstallRemoval.ChannelActions, c => Assert.DoesNotContain(c, actions.Select(a => a[0])));
        Assert.All(UninstallRemoval.ChannelActions, c => Assert.DoesNotContain(c, msi.Rows("InstallExecuteSequence", "Action").Select(r => r[0])));
        Assert.Contains("SetRustCleanupData", msi.Rows("InstallExecuteSequence", "Action").Select(r => r[0]));
        Assert.Empty(UninstallRemoval.PersonPathProblems(actions));
        Assert.Empty(Problems(msi));
        Assert.False(UninstallRemoval.Apply(msi));
    }

    [Theory]
    [InlineData("[%TEMP]\\x", 51)]
    [InlineData("[LocalAppDataFolder]x", 51)]
    [InlineData("[AppDataFolder]x", 51)]
    [InlineData("[%USERPROFILE]", 51)]
    [InlineData("[PersonalFolder]x", 51)]
    [InlineData("[%ANYTHING]\\x", 51)]
    [InlineData("[TempFolder]x", 51 + 64)]   // a setter with a flag (continue on error) is still a setter
    [InlineData("[TempFolder]x", 51 + 256)]
    public void AnyOtherSystemActionGivenAPersonsFolderIsAProblem(string target, int setterType)
    {
        FakeMsi msi = FakeMsi.AsVpkMakesIt();
        Assert.True(UninstallRemoval.Apply(msi));
        msi.Insert("CustomAction", ("Action", "SetOther"), ("Type", setterType), ("Source", "OtherDeferred"), ("Target", target));
        msi.Insert("CustomAction", ("Action", "OtherDeferred"), ("Type", 1 + 1024 + 2048), ("Source", "RustDll"), ("Target", "Other"));
        Assert.Contains(Problems(msi), p => p.StartsWith("SetOther gives OtherDeferred, which runs as the system", StringComparison.Ordinal));
        msi.Delete("CustomAction", "Action", "OtherDeferred");
        msi.Insert("CustomAction", ("Action", "OtherDeferred"), ("Type", 1 + 1024), ("Source", "RustDll"), ("Target", "Other"));   // impersonated: the person's own rights
        Assert.Empty(Problems(msi));
    }

    [Fact]
    public void AddingItAgainChangesNothingAndCommitsNothing()
    {
        FakeMsi msi = FakeMsi.AsVpkMakesIt();
        Assert.True(UninstallRemoval.Apply(msi));
        string[][] before = [.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target"), .. msi.Rows("InstallExecuteSequence", "Action", "Condition", "Sequence")];
        Assert.False(UninstallRemoval.Apply(msi));
        Assert.Equal(1, msi.Commits);   // only the first
        Assert.Equal(before, [.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target"), .. msi.Rows("InstallExecuteSequence", "Action", "Condition", "Sequence")]);
    }

    [Fact]
    public void ItIsNotAddedToAnMsiItDoesNotFitAndNothingIsChangedOrCommitted()
    {
        FakeMsi none = FakeMsi.AsVpkMakesIt();
        _ = none.Without("File", "File", HelperKey(none));
        FakeMsi two = FakeMsi.AsVpkMakesIt().Add("Component", ("Component", "cTwo"), ("Directory_", "dCurrent")).Add("File", ("File", "kTwo"), ("Component_", "cTwo"), ("FileName", "x.exe|PuddleJumper.Elevated.exe"));
        FakeMsi differentAction = FakeMsi.AsVpkMakesIt().Add("CustomAction", ("Action", UninstallRemoval.ActionName), ("Type", "1089"), ("Source", "RustDll"), ("Target", "x"));
        FakeMsi elsewhere = FakeMsi.AsVpkMakesIt().Add("InstallExecuteSequence", ("Action", UninstallRemoval.ActionName), ("Condition", "NOT REMOVE"), ("Sequence", "4003"));
        FakeMsi taken = FakeMsi.AsVpkMakesIt().Add("InstallExecuteSequence", ("Action", "SomethingElse"), ("Condition", string.Empty), ("Sequence", "3450"));
        FakeMsi noRemoveFiles = FakeMsi.AsVpkMakesIt().Without("InstallExecuteSequence", "Action", "RemoveFiles");
        FakeMsi tooLate = FakeMsi.AsVpkMakesIt().Set("InstallExecuteSequence", "Action", "RemoveFiles", "Sequence", "3400");   // the helper would be gone before it ran
        FakeMsi tooEarly = FakeMsi.AsVpkMakesIt().Set("InstallExecuteSequence", "Action", "InstallInitialize", "Sequence", "3460");
        foreach (FakeMsi msi in new[] { none, two, differentAction, elsewhere, taken, noRemoveFiles, tooLate, tooEarly })
        {
            int before = msi.Rows("CustomAction", "Action").Count + msi.Rows("InstallExecuteSequence", "Action").Count;
            _ = Assert.Throws<InvalidOperationException>(() => UninstallRemoval.Apply(msi));
            Assert.Equal(0, msi.Commits);
            Assert.Equal(before, msi.Rows("CustomAction", "Action").Count + msi.Rows("InstallExecuteSequence", "Action").Count);
        }
    }

    [Fact]
    public void AReleaseWithoutItFailsThePackBecauseUninstallingFromWindowsListWouldLeaveSharingRunning()
    {
        Assert.Contains(Problems(FakeMsi.AsVpkMakesIt()), p => p.Contains("no PjRemoveSharingOnUninstall", StringComparison.Ordinal) && p.Contains("leave the proxy running", StringComparison.Ordinal));
        Assert.Contains(Problems(FakeMsi.AsVpkMakesIt()), p => p.Contains("not in the InstallExecuteSequence", StringComparison.Ordinal));
        Assert.Empty(Problems(FakeMsi.Real()));
    }

    [Theory]
    [InlineData("Type", "1089")]   // as the app's own hooks run: as the person
    [InlineData("Type", "3090")]   // without "continue whatever it returns" (3154 - 64): a failure would fail the removal
    [InlineData("Type", "1106")]   // impersonated: it would run as the person, with no administrator rights
    [InlineData("Type", "2130")]   // not deferred (18 + 64 + 2048): it would run before the install script
    [InlineData("Source", "kSomethingElse")]
    [InlineData("Target", "--remove-for-uninstall --extra")]
    [InlineData("Target", "")]
    public void AnyChangeToTheActionItselfIsAProblem(string column, string value)
    {
        FakeMsi msi = FakeMsi.Real().Set("CustomAction", "Action", UninstallRemoval.ActionName, column, value);
        Assert.NotEmpty(Problems(msi));
    }

    [Theory]
    [InlineData("REMOVE=\"ALL\"")]   // an upgrade would run it: every upgrade would delete a working proxy
    [InlineData("NOT UPGRADINGPRODUCTCODE")]   // a repair, even an install, would run it
    [InlineData("REMOVE=\"ALL\" OR NOT UPGRADINGPRODUCTCODE")]
    [InlineData("(REMOVE=\"ALL\") AND NOT UPGRADINGPRODUCTCODE")]
    [InlineData("")]
    [InlineData("NOT REMOVE")]
    public void AnyConditionButTheExactOneIsAProblem(string condition)
    {
        FakeMsi msi = FakeMsi.Real().Set("InstallExecuteSequence", "Action", UninstallRemoval.ActionName, "Condition", condition);
        Assert.Contains(Problems(msi), p => p.Contains("an upgrade or a repair could remove the proxy", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("1450")]   // before InstallInitialize: not in the install script at all
    [InlineData("3500")]   // not before RemoveFiles
    [InlineData("3600")]   // after the files are gone
    [InlineData("4003")]
    public void AnyPlaceButTheExactOneBetweenInstallInitializeAndRemoveFilesIsAProblem(string sequence)
    {
        FakeMsi msi = FakeMsi.Real().Set("InstallExecuteSequence", "Action", UninstallRemoval.ActionName, "Sequence", sequence);
        Assert.Contains(Problems(msi), p => p.Contains("sequence", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ADifferentActionThatAlsoStartsTheHelperIsAProblem()
    {
        FakeMsi msi = FakeMsi.Real();
        _ = msi.Add("CustomAction", ("Action", "StartTheHelper"), ("Type", "18"), ("Source", HelperKey(msi)), ("Target", "--anything"));
        Assert.Contains(Problems(msi), p => p.Contains("StartTheHelper also starts the helper", StringComparison.Ordinal));
    }

    [Fact]
    public void TheInspectionOfAReleaseSaysSoAndFailsWhenTheActionIsMissing()
    {
        string folder = Path.Combine(_scratch, "release");
        Directory.CreateDirectory(folder);
        using (ZipArchive zip = ZipFile.Open(Path.Combine(folder, PackFacts.PackageName(CurrentVersion.Number)), ZipArchiveMode.Create))
        {
            foreach (string file in PackFacts.LayoutFiles.Append("Squirrel.exe"))
            {
                using StreamWriter w = new(zip.CreateEntry("lib/app/" + file.Replace('\\', '/')).Open());
                w.Write("x");
            }
            using StreamWriter nuspec = new(zip.CreateEntry("PuddleJumper.nuspec").Open());
            nuspec.Write($"<package><metadata><id>PuddleJumper</id><version>{CurrentVersion.Number}</version><mainExe>PuddleJumper.App.exe</mainExe><rid>win-x64</rid><shortcutLocations>StartMenuRoot</shortcutLocations></metadata></package>");
        }
        File.WriteAllText(Path.Combine(folder, PackFacts.MsiName(CurrentVersion.Number)), "an MSI");
        Inspection good = ReleaseInspector.Inspect(folder, CurrentVersion.Number, FakeMsi.RepoArt, _ => FakeMsi.Real());
        Assert.Empty(good.Problems);
        Assert.Contains(good.Report, l => l.Contains("also removes sharing", StringComparison.Ordinal) && l.Contains("an upgrade or a repair does not run it", StringComparison.Ordinal));
        Assert.NotEmpty(ReleaseInspector.Inspect(folder, CurrentVersion.Number, FakeMsi.RepoArt, _ => FakeMsi.AsVpkMakesIt()).Problems);
    }

    // ---- the file: a copy is changed and checked, and only then does it replace the original

    private string MsiStandIn(string name)
    {
        string path = Path.Combine(_scratch, name + ".msi");
        File.WriteAllText(path, "the MSI as vpk made it");
        return path;
    }

    [Fact]
    public void TheFileIsReplacedByTheCheckedCopyAndNoCopyIsLeftBehind()
    {
        string msi = MsiStandIn("replaced");
        FakeMsi edited = FakeMsi.AsVpkMakesIt();
        string? opened = null;
        edited.OnCommit = () => File.WriteAllText(opened!, "the MSI with the action");
        bool changed = UninstallRemoval.PatchFile(msi, path => { opened = path; return edited; }, _ => edited);
        Assert.True(changed);
        Assert.Equal("the MSI with the action", File.ReadAllText(msi));
        Assert.EndsWith(".patching", opened, StringComparison.Ordinal);   // the copy was what was changed
        Assert.Equal([msi], Directory.GetFiles(_scratch, "replaced*"));
    }

    [Fact]
    public void AFileThatAlreadyHasTheActionIsNotTouched()
    {
        string msi = MsiStandIn("already");
        DateTime written = File.GetLastWriteTimeUtc(msi);
        Assert.False(UninstallRemoval.PatchFile(msi, _ => FakeMsi.Real(), _ => FakeMsi.Real()));
        Assert.Equal("the MSI as vpk made it", File.ReadAllText(msi));
        Assert.Equal(written, File.GetLastWriteTimeUtc(msi));
        Assert.Equal([msi], Directory.GetFiles(_scratch, "already*"));
    }

    [Fact]
    public void AFileThatCannotBePatchedOrDoesNotCheckAfterwardsIsLeftExactlyAsItWasWithNoCopyBehind()
    {
        string cannot = MsiStandIn("cannot");
        FakeMsi noHelper = FakeMsi.AsVpkMakesIt();
        _ = noHelper.Without("File", "File", HelperKey(noHelper));
        _ = Assert.Throws<InvalidOperationException>(() => UninstallRemoval.PatchFile(cannot, _ => noHelper, _ => noHelper));
        Assert.Equal("the MSI as vpk made it", File.ReadAllText(cannot));
        Assert.Equal([cannot], Directory.GetFiles(_scratch, "cannot*"));

        string unchecked1 = MsiStandIn("unchecked");
        FakeMsi edited = FakeMsi.AsVpkMakesIt();
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(() => UninstallRemoval.PatchFile(unchecked1, _ => edited, _ => FakeMsi.AsVpkMakesIt()));   // what is read back is not what was written
        Assert.Contains("did not check", e.Message, StringComparison.Ordinal);
        Assert.Equal("the MSI as vpk made it", File.ReadAllText(unchecked1));
        Assert.Equal([unchecked1], Directory.GetFiles(_scratch, "unchecked*"));
    }

    // ---- the real Windows Installer, on a copy

    private static string? RealMsi()
    {
        string dir = Repo.File("dist/PuddleJumper/releases");   // the newest packed MSI, its version in its name (#87)
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "PuddleJumper-*-win.msi").Order(StringComparer.Ordinal).LastOrDefault() : null;
    }

    private sealed class OnARealMsiFactAttribute : FactAttribute
    {
        public OnARealMsiFactAttribute()
        {
            if (RealMsi() is null) { Skip = "no MSI in dist\\PuddleJumper\\releases (tests\\check.ps1 -Pack, or the pack commands in docs\\packaging-puddle-jumper.md, make one)"; }
        }
    }

    [OnARealMsiFact]
    public void OnACopyOfTheRealMsiTheActionIsAddedThroughWindowsInstallerOnceAndTheOriginalIsNeverTouched()
    {
        string original = RealMsi()!;
        string before = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(original)));
        string copy = Path.Combine(_scratch, "real-copy.msi");
        File.Copy(original, copy);
        bool alreadyThere;
        using (WindowsInstallerTables look = new(copy)) { alreadyThere = UninstallRemoval.Problems(look).Count == 0; }
        bool changed = UninstallRemoval.PatchFile(copy, p => new WindowsInstallerTables(p, write: true), p => new WindowsInstallerTables(p));
        Assert.Equal(!alreadyThere, changed);
        using (WindowsInstallerTables after = new(copy))
        {
            Assert.Empty(UninstallRemoval.Problems(after));
            string[] action = after.Rows("CustomAction", "Action", "Type", "Source", "Target").Single(r => r[0] == UninstallRemoval.ActionName);
            Assert.Equal(["3154", "--remove-for-uninstall"], [action[1], action[3]]);
            Assert.Equal(["PjRemoveSharingOnUninstall", "REMOVE=\"ALL\" AND NOT UPGRADINGPRODUCTCODE", "3450"], after.Rows("InstallExecuteSequence", "Action", "Condition", "Sequence").Single(r => r[0] == UninstallRemoval.ActionName));
            Assert.EndsWith(@"current\PuddleJumper.Elevated.exe", ReleaseInspector.FileKeys(after).Single(f => f.Key == action[2]).Path, StringComparison.Ordinal);
            Assert.Empty(after.Rows("CustomAction", "Action").Select(r => r[0]).Intersect(UninstallRemoval.HookActions));   // Windows Installer took vpk's hooks out of both tables
            Assert.Empty(after.Rows("InstallExecuteSequence", "Action").Select(r => r[0]).Intersect(UninstallRemoval.HookActions));
            Assert.Contains("RustCleanup", after.Rows("InstallExecuteSequence", "Action").Select(r => r[0]));   // and left the clean-up (a virtual machine decides about it)
        }
        Assert.False(UninstallRemoval.PatchFile(copy, p => new WindowsInstallerTables(p, write: true), p => new WindowsInstallerTables(p)));   // a second run finds it and changes nothing
        Assert.Equal(before, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(original))));
        Assert.Equal([copy], Directory.GetFiles(_scratch, "real-copy*"));
    }
}
