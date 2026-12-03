// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The sc.exe command lines a Snowflake proxy's service needs, and the readers for what sc.exe prints (issue #125).</summary>
public sealed class SnowflakeServiceCommandsTests
{
    [Fact]
    public void CreateMakesALocalServiceThatIsNotStartedYetAsItsOwnProcess()
    {
        string[] a = SnowflakeServiceCommands.Create("MidwaySnowflake", "Midway Snowflake proxy", "\"C:\\ProgramData\\Midway\\Snowflake\\midway-snowflake.exe\" -config \"C:\\ProgramData\\Midway\\Snowflake\\snowflake.conf\"");
        Assert.Equal(["create", "MidwaySnowflake", "binPath=", "\"C:\\ProgramData\\Midway\\Snowflake\\midway-snowflake.exe\" -config \"C:\\ProgramData\\Midway\\Snowflake\\snowflake.conf\"", "DisplayName=", "Midway Snowflake proxy", "type=", "own", "start=", "demand", "obj=", "NT AUTHORITY\\LocalService"], a);
    }

    [Fact]
    public void EachCommandIsExactlyWhatTheSetupToolRuns()
    {
        const string n = "MidwaySnowflake";
        Assert.Equal(["sidtype", n, "unrestricted"], SnowflakeServiceCommands.SidType(n));
        Assert.Equal(["privs", n, "SeChangeNotifyPrivilege"], SnowflakeServiceCommands.Privs(n));
        Assert.Equal(["failure", n, "reset=", "86400", "actions=", "restart/60000/restart/60000/restart/300000"], SnowflakeServiceCommands.FailureActions(n));
        Assert.Equal(["failureflag", n, "1"], SnowflakeServiceCommands.FailureFlag(n));
        Assert.Equal(["config", n, "start=", "delayed-auto"], SnowflakeServiceCommands.DelayedStart(n));
        Assert.Equal(["description", n, SnowflakeServiceCommands.Description], SnowflakeServiceCommands.Describe(n));
        Assert.Equal(["sdset", n, "D:(A;;GA;;;SY)"], SnowflakeServiceCommands.SdSet(n, "D:(A;;GA;;;SY)"));
        Assert.Equal(["start", n], SnowflakeServiceCommands.Start(n));
        Assert.Equal(["stop", n], SnowflakeServiceCommands.Stop(n));
        Assert.Equal(["delete", n], SnowflakeServiceCommands.Delete(n));
        Assert.Equal(["sdshow", n], SnowflakeServiceCommands.SdShow(n));
        Assert.Equal(["showsid", n], SnowflakeServiceCommands.ShowSid(n));
        Assert.Equal(["queryex", n], SnowflakeServiceCommands.QueryWithProcess(n));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1Midway")]
    [InlineData("Midway Snowflake")]
    [InlineData("Midway&calc")]
    [InlineData("Midway\"x")]
    [InlineData("..\\x")]
    [InlineData("MidwaySnowflake\n")]
    public void ANameThatIsNotAPlainServiceNameNeverReachesACommandLine(string name)
    {
        Assert.Throws<ArgumentException>(() => SnowflakeServiceCommands.Start(name));
        Assert.Throws<ArgumentException>(() => SnowflakeServiceCommands.Create(name, "x", "y"));
        Assert.Throws<ArgumentException>(() => SnowflakeServiceCommands.SdSet(name, "D:"));
    }

    [Fact]
    public void TheServiceSidIsReadFromShowsidOutput()
    {
        const string output = "\r\nSERVICE NAME: MidwaySnowflake\r\nSERVICE SID: S-1-5-80-152256722-2594839108-4060950785-3309313880-3294824021\r\nSTATUS: Active\r\n";
        Assert.Equal("S-1-5-80-152256722-2594839108-4060950785-3309313880-3294824021", SnowflakeServiceCommands.ParseServiceSid(output));
        Assert.Null(SnowflakeServiceCommands.ParseServiceSid("SERVICE SID: S-1-5-18"));
        Assert.Null(SnowflakeServiceCommands.ParseServiceSid(""));
    }

    [Fact]
    public void TheStateAndProcessAreReadFromQueryexOutput()
    {
        const string output = "SERVICE_NAME: MidwaySnowflake\r\n        TYPE               : 10  WIN32_OWN_PROCESS  \r\n        STATE              : 4  RUNNING \r\n                                (STOPPABLE, PAUSABLE, ACCEPTS_SHUTDOWN)\r\n        WIN32_EXIT_CODE    : 0  (0x0)\r\n        PID                : 1234\r\n";
        Assert.Equal("RUNNING", SnowflakeServiceCommands.ParseState(output));
        Assert.Equal(1234, SnowflakeServiceCommands.ParseProcessId(output));
        Assert.Equal("PAUSED", SnowflakeServiceCommands.ParseState("        STATE              : 7  PAUSED \r\n"));
        Assert.Null(SnowflakeServiceCommands.ParseState("nothing here"));
        Assert.Null(SnowflakeServiceCommands.ParseProcessId("nothing here"));
    }

    [Fact]
    public async Task TheRealScExeReportsAServiceThatDoesNotExistAsErrorTwelveSixty()
    {
        ScResult r = await new ScExe().RunAsync(SnowflakeServiceCommands.QueryWithProcess("MidwayNoSuchServiceForTests"), CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal(1060, r.ExitCode);
    }
}