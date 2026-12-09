// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The one custom action in Puddle Jumper's MSI, so that uninstalling from Windows' list of apps removes sharing too (issue sgc-labs/Chappaai#222): what
/// it is, that the WiX source declares it so, and that an MSI without it, or with it changed in any way that matters, fails the pack.
/// </summary>
public sealed class PjUninstallRemovalTests
{
    private static string HelperKey(FakeMsi msi) => UninstallRemoval.HelperKeys(msi).Single();

    private static IReadOnlyList<string> Problems(FakeMsi msi) => UninstallRemoval.Problems(msi);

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
        Assert.Contains("Before=\"RemoveFiles\"", placed, StringComparison.Ordinal);
        Assert.Contains("Condition=\"REMOVE=&quot;ALL&quot; AND NOT UPGRADINGPRODUCTCODE\"", placed, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHelpersSupportFolderIsRemovedWithWhatWasInItAndTheRemovalsOwnLockIsTheHelpersToDelete()
    {
        // #135: the MSI's rows match only the files there when the removal's script is written (Microsoft Learn, "RemoveFile table", "RemoveFiles action"), so
        // they remove a log or lock from an earlier run; the lock the removal's own helper makes, after that, is deleted by the helper (HelperLock.RemoveFiles).
        string package = File.ReadAllText(Repo.File("installer/Package.wxs"));
        System.Text.RegularExpressions.Match folder = System.Text.RegularExpressions.Regex.Match(package,
            "<Directory Id=\"SupportFolder\" Name=\"(?<name>[^\"]+)\">(?<body>.*?)</Directory>", System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(folder.Success, "installer/Package.wxs has no SupportFolder");
        Assert.Equal(Sgc.Core.SupportLogStore.FolderName, folder.Groups["name"].Value);   // the folder the helper keeps its lock and log in
        string body = folder.Groups["body"].Value;
        Assert.Contains("<RemoveFile Id=\"SupportFiles\" Name=\"*\" On=\"uninstall\" />", body, StringComparison.Ordinal);
        Assert.Contains("<RemoveFolder Id=\"SupportFolder\" On=\"uninstall\" />", body, StringComparison.Ordinal);
        Assert.Contains("<Directory Id=\"SupportFolder\"", package[package.IndexOf("<Directory Id=\"CurrentFolder\"", StringComparison.Ordinal)..], StringComparison.Ordinal);   // in the helper's own folder, current

        // what the helper deletes is what it makes there, and no other name: never the log, which only the MSI's rows remove
        Assert.Equal("helper.lock", Sgc.Core.HelperLock.FileName);
        Assert.Equal("support.lock", Sgc.Core.SupportLogStore.GuardName);
    }

    [Fact]
    public void AnMsiWithoutItFailsThePackBecauseUninstallingFromWindowsListWouldLeaveSharingRunning()
    {
        FakeMsi without = FakeMsi.Real().Without("CustomAction", "Action", UninstallRemoval.ActionName).Without("InstallExecuteSequence", "Action", UninstallRemoval.ActionName);
        Assert.Contains(Problems(without), p => p.Contains("no PjRemoveSharingOnUninstall", StringComparison.Ordinal) && p.Contains("leave the proxy running", StringComparison.Ordinal));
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
    public void AnyPlaceButOneBetweenInstallInitializeAndRemoveFilesIsAProblem(string sequence) =>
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
