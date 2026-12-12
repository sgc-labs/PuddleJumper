// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The library's sentences about a speed limit name Puddle Jumper's (sgc-labs/sgc-shared#85): the app hands the name in, the same Windows policy name as before, and both of its
/// programs (the window and the helper that runs with permission) do so before anything can be said.
/// </summary>
public sealed class PjSpeedLimitNameTests
{
    private static string Read(string relative) => File.ReadAllText(Repo.File(relative));

    private const string Sets = "LibraryNames.Give();";

    [Fact]
    public void TheNameIsTheWindowsPolicyNameItAlwaysWas()
    {
        Assert.Equal("SgcLabs-SgcSnowflake", SnowflakeProxy.SpeedLimitName(SnowflakeProxy.ServiceName));
        Assert.Equal("SgcLabs-SgcSnowflake", AppIdentity.SpeedLimitName);
        Assert.Equal(SupportReportFile.AppName, AppIdentity.Name);   // the app's name as before, too
        Assert.Equal(MainWindow.AppName, LibraryNames.AppName);
    }

    [Fact]
    public void TheSentencesSayItWordForWord()
    {
        Assert.Equal("A Windows speed limit named SgcLabs-SgcSnowflake is already there, so nothing was changed.", ElevatedReasons.Say(ElevatedWhy.SpeedLimitInTheWay));
        Assert.Equal("Nothing was changed. A speed limit named SgcLabs-SgcSnowflake is in the way.", ElevatedReasons.OnShow(ElevatedWhy.SpeedLimitInTheWay));
    }

    [Fact]
    public void BothProgramsSetItAtTheirStart()
    {
        string app = Read("src/PuddleJumper.App/App.xaml.cs"), helper = Read("src/PuddleJumper.Elevated/Program.cs");
        Assert.Contains(Sets, app, StringComparison.Ordinal);
        Assert.True(app.IndexOf(Sets, StringComparison.Ordinal) < app.IndexOf("base.OnStartup", StringComparison.Ordinal), "the app sets it before anything else starts");
        Assert.Contains(Sets, helper, StringComparison.Ordinal);
        Assert.True(helper.IndexOf(Sets, StringComparison.Ordinal) < helper.IndexOf("ElevatedEntry.RunAsync", StringComparison.Ordinal), "the helper sets it before it runs anything");
    }
}
