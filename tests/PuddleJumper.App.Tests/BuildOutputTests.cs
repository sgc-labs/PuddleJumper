// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Xml.Linq;

namespace PuddleJumper.App.Tests;

/// <summary>
/// For Puddle Jumper's projects: no built .dll, .exe or .pdb, and no SourceLink map, names the user folder it was built in, and each
/// project's own PDB, .dll and SourceLink map write /_/ for the build folder (Directory.Build.props), so a build made outside any user folder, as on
/// GitHub, is checked too. The checks themselves are <see cref="OwnBuildOutput"/> (shared, and tested in Sgc.Shell.Tests).
/// </summary>
public sealed class BuildOutputTests
{
    private static readonly string[] Projects = ["PuddleJumper.App", "PuddleJumper.Core", "PuddleJumper.Elevated"];

    [Fact]
    public void BuildRecordsWhetherItWasMapped() => OwnBuildOutput.AssertTheBuildRecordsWhetherItWasMapped();

    [Fact]
    public void OnlyDependabotWorksThePackagesOutAgain()
    {
        XElement props = XDocument.Load(Repo.File("Directory.Build.props")).Root!;
        string When(string name) => (string?)props.Descendants(name).Single().Parent!.Attribute("Condition") ?? "";

        Assert.Equal("'$(MSBuildProjectExtension)' == '.csproj'", When("RestorePackagesWithLockFile"));
        Assert.Equal("'$(MSBuildProjectExtension)' == '.csproj' And '$(GITHUB_ACTIONS)' == 'true' And '$(DEPENDABOT)' != 'true'", When("RestoreLockedMode"));
        // it overrides locked mode (NU1512)
        Assert.Equal("'$(MSBuildProjectExtension)' == '.csproj' And '$(DEPENDABOT)' == 'true'", When("RestoreForceEvaluate"));
    }

    // Release, and Debug when GITHUB_ACTIONS is true
    [MappedBuildFact]
    public void ReleaseBuildNamesNoUserFolder() => OwnBuildOutput.AssertNamesNoUserFolder(Projects);

    // Debug, except on GitHub
    [UnmappedBuildFact]
    public void DebugBuildStillNamesItsFolder() => OwnBuildOutput.AssertADebugBuildStillNamesItsFolder("PuddleJumper.App", Projects);
}
