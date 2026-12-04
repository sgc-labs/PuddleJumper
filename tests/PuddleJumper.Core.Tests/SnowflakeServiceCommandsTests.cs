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
    public async Task TheRealScExeReportsAServiceThatDoesNotExistAsErrorTwelveSixtyAndPrintsIt()
    {
        ScResult r = await new ScExe().RunAsync(SnowflakeServiceCommands.QueryWithProcess("PjNoSuch" + Guid.NewGuid().ToString("N")), CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal(1060, r.ExitCode);
        Assert.True(r.Said(SnowflakeService.NotFound), r.Output);
        Assert.False(r.Said(SnowflakeService.MarkedForDeletion));
    }

    // ---- an sc.exe another program ended early (#291): it chose the exit code, and sc.exe printed nothing

    [Fact]
    public void ASuccessThatPrintedNothingIsNotASuccess()
    {
        Assert.False(new ScResult(0, "").Ok);
        Assert.False(new ScResult(0, " \r\n").Ok);
        Assert.True(new ScResult(0, "[SC] ChangeServiceConfig SUCCESS\r\n").Ok);
    }

    [Theory]
    [InlineData(1060, "[SC] OpenService FAILED 1060:\r\n\r\nThe specified service does not exist as an installed service.\r\n\r\n", 1060, true)]
    [InlineData(1060, "[SC] EnumQueryServicesStatus:OpenService FAILED 1060:\r\n\r\n", 1060, true)]
    [InlineData(1060, "[SC] OpenService \u00C9CHEC 1060 :\r\n\r\n", 1060, true)]   // the words in another language, and a space before the colon
    [InlineData(1060, "[SC] OpenService FAILED 1060\u00A0:\r\n", 1060, true)]
    [InlineData(1060, "[SC] OpenService FAILED 1060\uFF1A\r\n", 1060, true)]
    [InlineData(1072, "[SC] DeleteService FAILED 1072:\r\n\r\nThe specified service has been marked for deletion.\r\n", 1072, true)]
    [InlineData(1060, "", 1060, false)]   // ended early: nothing printed
    [InlineData(1072, "", 1072, false)]
    [InlineData(1060, "[SC] OpenService FAILED 11060:\r\n", 1060, false)]
    [InlineData(1060, "[SC] OpenService FAILED 10601:\r\n", 1060, false)]
    [InlineData(1060, "        PID                : 1060\r\n", 1060, false)]   // the number, but not as sc.exe's failure
    [InlineData(1072, "[SC] OpenService FAILED 1060:\r\n", 1072, false)]   // printed one error, ended with another
    [InlineData(1060, "[SC] OpenService FAILED 1060:\r\n", 1072, false)]
    [InlineData(0, "[SC] DeleteService SUCCESS\r\n", 0, false)]
    public void AFailureCountsOnlyWhenScExeEndedWithItsNumberAndPrintedIt(int exitCode, string output, int asked, bool said) =>
        Assert.Equal(said, new ScResult(exitCode, output).Said(asked));

    [Fact]
    public async Task AQueryThatEndedWithTwelveSixtyButPrintedNothingIsNotAServiceThatIsGone()
    {
        FakePc pc = new() { ServiceState = "RUNNING", QueryAnswer = new ScResult(SnowflakeService.NotFound, "") };
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => new SnowflakeService(pc, (_, _) => Task.CompletedTask).StateAsync("MidwaySnowflake", CancellationToken.None));
    }

    [Theory]
    [InlineData(SnowflakeService.MarkedForDeletion)]
    [InlineData(SnowflakeService.NotFound)]
    [InlineData(0)]
    public async Task ADeleteThatPrintedNothingIsNeverTakenAsDone(int exitCode)
    {
        FakePc pc = new() { ServiceState = "STOPPED", DeleteExitCode = exitCode, DeleteOutput = "" };
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => new SnowflakeService(pc, (_, _) => Task.CompletedTask).DeleteAsync("MidwaySnowflake", CancellationToken.None));
    }
}