// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace PuddleJumper.App.Tests;

/// <summary>
/// Issue sgc-labs/Chappaai#175: Puddle Jumper keeps its logos and icon in its own folder (assets\logo-pj), so splitting the repository per app (sgc-labs/Chappaai#80) takes the folder
/// with the app and untangles nothing. The checks are shared (<see cref="AssetOwnershipRules"/>): a project may only name its own app's folder, and every
/// asset path of this app written anywhere in the repository (a project, a script, a workflow, a test, a document) is a path that exists.
/// </summary>
public sealed class AssetOwnershipTests
{
    // the folders that belong to this app; the one place that says which asset folder is whose
    private static readonly string[] Owners = ["src/PuddleJumper.App", "src/PuddleJumper.Setup", "tests/PuddleJumper.App.Tests"];

    [Fact]
    public void ProjectsOnlyNameTheirOwnAppsAssets() => AssetOwnershipRules.AssertProjectsOnlyNameTheirOwnAppsAssets("pj", Owners);

    [Fact]
    public void EveryAssetPathOfThisAppInTheRepositoryExists() => AssetOwnershipRules.AssertEveryAssetPathOfTheAppExists("pj");

    [Fact]
    public void NothingNamesTheOldLogoFolder() => AssetOwnershipRules.AssertNothingNamesTheOldLogoFolder();

    [Fact]
    public void TheAppsIconIsInItsOwnFolderAndNotInTheRepositoryRoot() => AssetOwnershipRules.AssertTheIconIsInTheAppsFolderAndNotInTheRepositoryRoot("pj", "PuddleJumper.ico");
}
