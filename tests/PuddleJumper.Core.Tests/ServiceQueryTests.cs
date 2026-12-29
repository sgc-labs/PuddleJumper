// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// What a service is and does, read from Windows' numbers rather than from sc.exe's printed labels, which Windows translates.
/// The real-PC tests only read: built-in services are asked about, none is changed.
/// </summary>
public sealed class ServiceQueryTests
{
    // ---- the service SID, worked out as Windows does

    [Theory]
    [InlineData("Spooler", "S-1-5-80-3951239711-1671533544-1416304335-3763227691-3930497994")]            // sc showsid Spooler, on the PC this was written on
    [InlineData("EventLog", "S-1-5-80-880578595-1860270145-482643319-2788375705-1540778122")]             // sc showsid EventLog
    [InlineData("TrustedInstaller", AdminOnly.TrustedInstallerSid)]                                         // the SID the shared library already pins
    [InlineData("SgcSnowflake", FakePc.ServiceSid)]                                                         // sc showsid SgcSnowflake
    public void TheServiceSidIsWorkedOutFromTheNameAsWindowsDoes(string name, string sid)
    {
        Assert.Equal(sid, ServiceIdentity.Sid(name));
        Assert.Matches(@"^S-1-5-80(-[0-9]+){5}\z", ServiceIdentity.Sid(name));
    }

    [Fact]
    public void TheServiceSidDoesNotDependOnHowTheNameIsWritten()
    {
        Assert.Equal(ServiceIdentity.Sid("Spooler"), ServiceIdentity.Sid("SPOOLER"));
        Assert.Equal(ServiceIdentity.Sid("Spooler"), ServiceIdentity.Sid("spooler"));
    }

    [Fact]
    public void TheServiceSidIsOneTheFolderRightsTake()
    {
        Assert.Contains(ServiceIdentity.Sid(SnowflakeProxy.ServiceName), SnowflakeLayoutRights.RootSddl(ServiceIdentity.Sid(SnowflakeProxy.ServiceName), FakePc.UserSid), StringComparison.Ordinal);   // the shape check there accepts it
    }

    [Theory]
    [InlineData("")]
    [InlineData("Sgc Snowflake")]
    [InlineData("Sgc\u00C4")]   // not ASCII: upper-casing it is not known to match Windows'
    [InlineData("a)(A;;GA;;;WD")]
    public void OnlyAPlainServiceNameIsTaken(string name)
    {
        _ = Assert.Throws<ArgumentException>(() => ServiceIdentity.Sid(name));
    }

    [Theory]
    [ServiceData("Spooler")]
    [InlineData("EventLog")]
    [InlineData("TrustedInstaller")]
    public void WindowsNamesTheWorkedOutSidAsTheService(string name)
    {
        string account = new SecurityIdentifier(ServiceIdentity.Sid(name)).Translate(typeof(NTAccount)).Value;
        Assert.EndsWith(@"\" + name, account, StringComparison.OrdinalIgnoreCase);   // the domain part may be translated; the service's name is not
    }

    // ---- the numbers Windows gives, as the names the code compares

    [Theory]
    [InlineData(1, "STOPPED")]
    [InlineData(2, "START_PENDING")]
    [InlineData(3, "STOP_PENDING")]
    [InlineData(4, "RUNNING")]
    [InlineData(5, "CONTINUE_PENDING")]
    [InlineData(6, "PAUSE_PENDING")]
    [InlineData(7, "PAUSED")]
    [InlineData(0, null)]
    [InlineData(8, null)]
    public void EachStateNumberHasTheNameScExeGivesIt(int state, string? name)
    {
        Assert.Equal(name, new ServiceStatus(state, 0).StateName);
    }

    [Theory]
    [InlineData(2, true, "delayed-auto")]
    [InlineData(2, false, "auto")]
    [InlineData(3, false, "demand")]
    [InlineData(3, true, "demand")]       // the delay counts only for an automatic start, as sc qc shows it
    [InlineData(4, false, "disabled")]
    [InlineData(0, false, null)]          // boot and system starts are for drivers
    [InlineData(1, false, null)]
    public void EachStartTypeIsTheOneScConfigTakes(int code, bool delayed, string? type)
    {
        Assert.Equal(type, new ServiceConfig(@"""C:\a b\sgc-snowflake.exe""", code, delayed).StartType);
    }

    // ---- the real PC: read-only questions about built-in services

    [Fact]
    public void AServiceThatIsNotThereIsNullNotAnError()
    {
        WindowsServiceQuery query = new();
        string name = "PjNoSuch" + Guid.NewGuid().ToString("N");
        Assert.Null(query.Status(name));
        Assert.Null(query.Config(name));
    }

    [Theory]
    [InlineData("EventLog")]
    [InlineData("SamSs")]
    public void WhetherAServiceHasItsOwnIdentityIsAsWindowsKeepsIt(string service)
    {
        using Microsoft.Win32.RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + service);
        Assert.Equal(key?.GetValue("ServiceSidType") is int and not 0, new WindowsServiceQuery().Config(service)!.HasIdentity);
    }

    /// <summary>A program is ended by its number only where these two allow it, so they are read from real services of each kind.</summary>
    [Fact]
    public void WhetherAProcessIsTheServicesAloneIsAsWindowsSays()
    {
        WindowsServiceQuery query = new();
        Assert.True(query.Status("SamSs")!.InSystemProcess);
        Assert.False(query.Status("EventLog")!.InSystemProcess);
        Assert.False(query.Config("SamSs")!.OwnProcess);
        Assert.True(query.Config("msiserver")!.OwnProcess);
    }

    [Fact]
    public void TheEventLogServiceIsRunningInItsOwnProcess()
    {
        ServiceStatus? status = new WindowsServiceQuery().Status("EventLog");   // Windows' own event log service is always up
        Assert.NotNull(status);
        Assert.Equal("RUNNING", status.StateName);
        Assert.True(status.ProcessId > 0);
        using Process process = Process.GetProcessById(status.ProcessId);
        Assert.Equal("svchost", process.ProcessName, ignoreCase: true);
    }

    [Theory]
    [InlineData("EventLog")]
    [ServiceData("Spooler")]
    [InlineData("TrustedInstaller")]
    public void TheConfigurationIsWhatWindowsKeepsInTheRegistry(string name)
    {
        ServiceConfig? config = new WindowsServiceQuery().Config(name);
        Assert.NotNull(config);
        using RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name, writable: false)!;
        string raw = (string)key.GetValue("ImagePath", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames)!;
        Assert.Equal(Environment.ExpandEnvironmentVariables(raw), config.ImagePath, ignoreCase: true);   // Windows gives the command line with its variables filled in
        Assert.Equal((int)key.GetValue("Start")!, config.StartCode);
        Assert.Equal(key.GetValue("DelayedAutostart") is int d && d != 0, config.Delayed);
    }

    [Fact]
    public void ADelayedAutomaticStartIsReadAsDelayed()
    {
        // The services above are not delayed on every PC, so the delayed flag's "true" is read from one that is, picked from the registry here: a
        // name written into the test could be set up differently on another PC.
        string? name = DelayedWindowsService();
        Assert.True(name is not null, "this Windows has no built-in service with a delayed automatic start");
        ServiceConfig? config = new WindowsServiceQuery().Config(name);
        Assert.NotNull(config);
        Assert.Equal(2, config.StartCode);
        Assert.True(config.Delayed, $"{name} is delayed in the registry but not read as delayed");
        Assert.Equal("delayed-auto", config.StartType);
    }

    /// <summary>The first service of Windows' own (its program is under the Windows folder; one service to a process, or shared) set to start automatically after a delay.</summary>
    private static string? DelayedWindowsService()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + @"\";
        using RegistryKey services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services", writable: false)!;
        foreach (string name in services.GetSubKeyNames().Order(StringComparer.OrdinalIgnoreCase))
        {
            using RegistryKey? key = services.OpenSubKey(name, writable: false);
            if (key is null) { continue; }
            if (key.GetValue("Start") is not 2 || key.GetValue("DelayedAutostart") is not 1 || key.GetValue("Type") is not (0x10 or 0x20)) { continue; }
            string image = Environment.ExpandEnvironmentVariables(key.GetValue("ImagePath") as string ?? string.Empty).TrimStart('"');
            if (image.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) { return name; }
        }

        return null;
    }

    // ---- nothing reads sc.exe's labels again

    [Fact]
    public void NoSourceRunsAnScQueryOrReadsALabelScExePrints()
    {
        string[] sources = Directory.GetFiles(Path.Join(RepoRoot.Path, "src"), "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(sources);
        foreach (string file in sources)
        {
            string text = File.ReadAllText(file);
            foreach (string word in new[] { "\"showsid\"", "\"queryex\"", "\"qc\"", "\"query\"", "SERVICE SID", "BINARY_PATH_NAME", "START_TYPE", "SERVICE_NAME" })
            {
                Assert.False(text.Contains(word, StringComparison.Ordinal), $"{Path.GetFileName(file)} has {word}");
            }
            Assert.False(Regex.IsMatch(text, @"(STATE|PID)\\s\*:"), $"{Path.GetFileName(file)} has a pattern for sc's STATE or PID line");   // as the old readers wrote them: STATE\s*:
        }
    }

    [Fact]
    public async Task TheRulesReadAreTheOnesScShows()
    {
        string? rules = WindowsServiceQuery.Rules("EventLog");
        ScResult sc = await new ScExe().RunAsync(SnowflakeServiceCommands.SdShow("EventLog"), CancellationToken.None);
        Assert.True(sc.Ok);
        Assert.NotNull(rules);
        Assert.StartsWith(rules, sc.Output.Trim(), StringComparison.Ordinal);   // sc also shows the audit rules, after these, where it may
        Assert.Null(WindowsServiceQuery.Rules("NoSuchServiceHere"));
    }
}
