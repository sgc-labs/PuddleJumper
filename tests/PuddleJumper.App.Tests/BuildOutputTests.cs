// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace PuddleJumper.App.Tests;

/// <summary>
/// The release gate for issue sgc-labs/Chappaai#146, for Puddle Jumper's projects: no built .dll, .exe or .pdb, and no SourceLink map, names the user folder it was built in, and each
/// project's own PDB, .dll and SourceLink map write /_/ for the build folder (Directory.Build.props), so a build made outside any user folder, as on
/// GitHub, is checked too. The checks themselves are <see cref="OwnBuildOutput"/> (shared, and tested in Sgc.Shell.Tests).
/// </summary>
public sealed class BuildOutputTests
{
    private static readonly string[] Projects = ["PuddleJumper.App", "PuddleJumper.Core", "PuddleJumper.Elevated"];

    [Fact]
    public void BuildRecordsWhetherItWasMapped() => OwnBuildOutput.AssertTheBuildRecordsWhetherItWasMapped();

    // Release, and Debug when GITHUB_ACTIONS is true
    [MappedBuildFact]
    public void ReleaseBuildNamesNoUserFolder() => OwnBuildOutput.AssertNamesNoUserFolder(Projects);

    // Debug, except on GitHub
    [UnmappedBuildFact]
    public void DebugBuildStillNamesItsFolder() => OwnBuildOutput.AssertADebugBuildStillNamesItsFolder("PuddleJumper.App", Projects);
}
