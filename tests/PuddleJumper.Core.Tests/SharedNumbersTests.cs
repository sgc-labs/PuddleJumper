// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Sgc.Core;

namespace PuddleJumper.Core.Tests;

/// <summary>The hourly numbers every Windows account may see: the text, the registry key it is in, and when set-up and an update make that key.</summary>
public sealed class SharedNumbersTests
{
    private const string Root = @"C:\ProgramData\SgcLabs-Test", Service = "SgcSnowflakeTest";

    /// <summary>25 past two, in a time zone of its own, so that the day is the PC's and not UTC's.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 2, 25, 0, TimeSpan.FromHours(10));

    private static string[] Lines(DateTimeOffset? written = null, string day = "2026-12-23", string month = "2026-12-01") =>
    [
        "version=1", "written=" + (written ?? Now.AddMinutes(-25)).ToUnixTimeSeconds(), "day=" + day, "day_connections=8", "day_kb=350",
        "month_start=" + month, "month_connections=44", "month_kb=4600",
    ];

    // ---- the text ----

    [Fact]
    public void TheNumbersAreRead() =>
        Assert.Equal(new SharedNumbers(Now.AddMinutes(-25).ToUniversalTime(), 8, 350, new DateOnly(2026, 12, 1), 44, 4600), SharedNumbers.Parse(Lines(), Now));

    [Fact]
    public void ALineItDoesNotKnowIsSkipped() => Assert.NotNull(SharedNumbers.Parse([.. Lines(), "later=1", "no sign", string.Empty], Now));

    [Theory]
    [InlineData(true, "servers=1")]
    [InlineData(false, "servers=0")]
    [InlineData(null, "servers=")]
    [InlineData(null, "servers=2")]
    [InlineData(null, "servers= 1")]
    [InlineData(null, "servers=yes")]
    [InlineData(null, "servers=0", "servers=0")]
    [InlineData(null, "servers=1", "servers=0", "servers=1")]
    public void WhetherTheServersAnsweredNeverCostsTheNumbers(bool? answered, params string[] said)
    {
        SharedNumbers? numbers = SharedNumbers.Parse([.. Lines(), .. said], Now);
        Assert.Equal((answered, 8L, 4600L), (numbers!.ServersAnswered, numbers.DayConnections, numbers.MonthKB));
        Assert.Null(SharedNumbers.Parse(Lines(), Now)!.ServersAnswered);
        Assert.Null(SharedNumbers.Parse([.. Lines(Now.AddHours(-2).AddMinutes(-1)), .. said], Now));   // too old: nothing is said of the servers either
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void ALineLeftOutSaidTwiceOrEmptyGivesNoNumbers(int at)
    {
        string[] lines = Lines();
        Assert.Null(SharedNumbers.Parse([.. lines.Where((_, i) => i != at)], Now));
        Assert.Null(SharedNumbers.Parse([.. lines, lines[at]], Now));
        lines[at] = lines[at][..(lines[at].IndexOf('=', StringComparison.Ordinal) + 1)];
        Assert.Null(SharedNumbers.Parse(lines, Now));
    }

    [Theory]
    [InlineData("version=2", 0)]
    [InlineData("written=99999999999999", 1)]
    [InlineData("day=23/12/2026", 2)]
    [InlineData("day_connections=-1", 3)]
    [InlineData("day_connections=1,000", 3)]
    [InlineData("day_kb=1e3", 4)]
    [InlineData("month_start=2026-12-32", 5)]
    [InlineData("month_connections= 4", 6)]
    [InlineData("month_kb=99999999999999999999", 7)]
    public void ATextThatIsNotTheirsGivesNoNumbers(string line, int at)
    {
        string[] lines = Lines();
        lines[at] = line;
        Assert.Null(SharedNumbers.Parse(lines, Now));
    }

    [Fact]
    public void OnlyTodaysNumbersOfTheLastTwoHoursAreShown()
    {
        Assert.NotNull(SharedNumbers.Parse(Lines(Now), Now));
        Assert.NotNull(SharedNumbers.Parse(Lines(Now.AddHours(-2)), Now));
        Assert.Null(SharedNumbers.Parse(Lines(Now.AddHours(-2).AddSeconds(-1)), Now));
        Assert.Null(SharedNumbers.Parse(Lines(Now.AddSeconds(1)), Now));             // still to come: the clock was put back
        Assert.Null(SharedNumbers.Parse(Lines(day: "2026-12-22"), Now));
        Assert.Null(SharedNumbers.Parse(Lines(month: "2026-12-24"), Now));
        Assert.NotNull(SharedNumbers.Parse(Lines(month: "2026-12-23"), Now));
    }

    [Fact]
    public void ATextFarTooLongIsNotRead() => Assert.Null(SharedNumbers.Parse([.. Lines(), new string('x', SharedNumbers.MaxChars)], Now));

    // ---- the key ----

    [Fact]
    public void TheKeysRightsLetEveryAccountReadAndTheServiceOnlyWriteValues()
    {
        string sid = ServiceIdentity.Sid(Service);
        RawSecurityDescriptor rights = new(SnowflakeLayoutRights.NumbersKeySddl(sid));
        Assert.Equal(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), rights.Owner);
        Assert.True(rights.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclProtected));
        Dictionary<string, int> masks = rights.DiscretionaryAcl!.Cast<CommonAce>().ToDictionary(a => a.SecurityIdentifier.Value, a => a.AccessMask);
        Assert.Equal(4, masks.Count);
        Assert.Equal((int)RegistryRights.FullControl, masks["S-1-5-32-544"]);
        Assert.Equal((int)RegistryRights.FullControl, masks["S-1-5-18"]);
        Assert.Equal((int)RegistryRights.ReadKey, masks["S-1-5-32-545"]);
        Assert.Equal((int)RegistryRights.SetValue, masks[sid]);   // no subkeys, so no links, and no rights to change
        Assert.All(rights.DiscretionaryAcl!.Cast<CommonAce>(), a => Assert.Equal(AceQualifier.AccessAllowed, a.AceQualifier));
    }

    [Fact]
    public void TheRealKeyIsMadeWithItsRightsAndPutRightAndReadBack() => InAHive(hive =>
    {
        RegistrySharedNumbersKey numbers = new(hive, _ => MySddl);
        Assert.False(numbers.Make(Service));   // no service, no key
        Assert.Null(hive.OpenSubKey(ServiceKeys.PathOf(Service)));
        using RegistryKey service = hive.CreateSubKey(ServiceKeys.PathOf(Service));

        Assert.True(numbers.Make(Service));
        Assert.Equal(MySddl, SddlOf(service));
        Assert.Null(SharedNumbers.Read(hive, Service, Now));   // nothing written yet

        using (RegistryKey key = service.OpenSubKey(SharedNumbers.KeyName, writable: true)!)
        {
            key.SetValue(SharedNumbers.ValueName, Lines(), RegistryValueKind.MultiString);
            RegistrySecurity wide = new();
            wide.SetSecurityDescriptorSddlForm(MySddl + "(A;;KA;;;WD)", AccessControlSections.Access);
            key.SetAccessControl(wide);
        }
        Assert.NotEqual(MySddl, SddlOf(service));
        Assert.True(numbers.Make(Service));
        Assert.Equal(MySddl, SddlOf(service));                                       // put right,
        Assert.Equal(44, SharedNumbers.Read(hive, Service, Now)!.MonthConnections);  // and the numbers are still there
    });

    private static readonly string[] s_settingsReset = ["version=1", "reason=settings-reset"], s_totalsLost = ["version=1", "reason=totals-lost"];

    [Fact]
    public void WhySharingWaitsIsReadFromAValueOfItsOwn() => InAHive(hive =>
    {
        Assert.Null(SharingWaits.Read(hive, Service));   // no service
        using RegistryKey key = hive.CreateSubKey(ServiceKeys.PathOf(Service) + '\\' + SharedNumbers.KeyName);
        Assert.Null(SharingWaits.Read(hive, Service));   // nothing waits
        key.SetValue(SharingWaits.ValueName, s_settingsReset);
        Assert.Equal(new StopFound(true, SettingsReset: true), SharingWaits.Read(hive, Service));
        key.SetValue(SharingWaits.ValueName, s_totalsLost);
        Assert.Equal(new StopFound(true, TotalsLost: true), SharingWaits.Read(hive, Service));
        key.SetValue(SharingWaits.ValueName, "version=1");   // another kind of value
        Assert.Null(SharingWaits.Read(hive, Service));
    });

    [Theory]
    [InlineData("version=2", "reason=settings-reset")]
    [InlineData("version=1", "reason=other")]
    [InlineData("version=1", "")]
    [InlineData("reason=settings-reset", "version=1")]
    [InlineData("version=1", "reason=settings-reset ")]
    public void AReasonThisVersionDoesNotKnowIsNone(string first, string second)
    {
        Assert.Null(SharingWaits.Parse([first, second]));
        Assert.Null(SharingWaits.Parse([first]));
        Assert.Null(SharingWaits.Parse([first, second, "more"]));
        Assert.Null(SharingWaits.Parse([]));
    }

    /// <summary>The words are the sharing program's own (<c>snowflake\host\waiting.go</c>).</summary>
    [Fact]
    public void TheProgramWritesTheseWords()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "PuddleJumper.sln"))) { d = d.Parent; }
        string source = File.ReadAllText(Path.Combine(d!.FullName, "snowflake", "host", "waiting.go"));
        foreach (string word in new[] { "settings-reset", "totals-lost", "version=", "reason=" }) { Assert.Contains(word, source, StringComparison.Ordinal); }
        Assert.Contains("waitingValue = \"" + SharingWaits.ValueName + "\"", File.ReadAllText(Path.Combine(d.FullName, "snowflake", "host", "summary_windows.go")), StringComparison.Ordinal);
    }

    [Fact]
    public void AValueOfAnotherKindIsNotRead() => InAHive(hive =>
    {
        Assert.False(SharedNumbers.HasAPlace(hive, Service));
        using RegistryKey key = hive.CreateSubKey(ServiceKeys.PathOf(Service) + '\\' + SharedNumbers.KeyName);
        key.SetValue(SharedNumbers.ValueName, string.Join('\n', Lines()));
        Assert.Null(SharedNumbers.Read(hive, Service, Now));
        Assert.True(SharedNumbers.HasAPlace(hive, Service));
    });

    [Fact]
    public void ALinkInTheKeysPlaceIsLeftAlone() => InAHive(hive =>
    {
        using RegistryKey service = hive.CreateSubKey(ServiceKeys.PathOf(Service));
        using RegistryKey other = hive.CreateSubKey("Other");
        string before = SddlOf(hive, "Other");
        MakeLink(service, SharedNumbers.KeyName, other);
        try
        {
            Assert.False(new RegistrySharedNumbersKey(hive, _ => MySddl).Make(Service));
            Assert.Equal(before, SddlOf(hive, "Other"));
        }
        finally
        {
            DeleteLink(service, SharedNumbers.KeyName);
        }
        Assert.NotNull(hive.OpenSubKey("Other"));
    });

    [Theory]
    [InlineData("")]
    [InlineData(@"..\Tcpip")]
    [InlineData(@"Sgc\Snowflake")]
    [InlineData("SgcSnowflake\n")]
    public void OnlyAPlainServiceNameMakesAPath(string name) => Assert.Throws<ArgumentException>(() => ServiceKeys.PathOf(name));

    // ---- when it is made ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SetUpMakesTheKeyBeforeTheFirstStartAndAFailureStopsNothing(bool fails)
    {
        FakePc pc = new() { NumbersKeyFails = fails };
        Assert.True((await SetUpAsync(pc)).Done);
        AssertMadeBeforeTheStart(pc);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUpdateMakesItForSharingSetUpByAnEarlierVersion(bool fails)
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc)).Done);
        pc.Folder![SnowflakeLayout.ExeName] = [1, 2, 3];   // an earlier version's program, so the update has one to put in and start
        pc.Log.Clear();
        pc.NumbersKeyFails = fails;
        ElevatedResult r = await ElevatedRunner.RunAsync(new SnowflakeUpdate(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, numbers: pc),
            new ElevatedRequest(SnowflakeUpdate.OperationName, new Dictionary<string, JsonElement> { ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid) }, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(r.Done, r.ToString());
        AssertMadeBeforeTheStart(pc);
    }

    private static void AssertMadeBeforeTheStart(FakePc pc)
    {
        int made = pc.Log.IndexOf("numbers key"), start = pc.Log.FindIndex(l => l.StartsWith("sc start", StringComparison.Ordinal));
        Assert.True(made >= 0 && start > made, string.Join(", ", pc.Log));
    }

    private static Dictionary<string, JsonElement> SetupArgs() => new()
    {
        ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10), ["capGB"] = JsonSerializer.SerializeToElement(0),
        ["capDay"] = JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false),
    };

    private static Task<ElevatedResult> SetUpAsync(FakePc pc) =>
        ElevatedRunner.RunAsync(new SnowflakeSetup(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, records: pc, numbers: pc),
            new ElevatedRequest(SnowflakeSetup.OperationName, SetupArgs(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    // ---- a hive of the test's own, under this account's ----

    /// <summary>This account in the administrators' place: a test has no right to give a key to them.</summary>
    private static readonly string MySddl = MakeMySddl();

    private static string MakeMySddl()
    {
        using WindowsIdentity me = WindowsIdentity.GetCurrent();
        RegistrySecurity s = new();
        s.SetSecurityDescriptorSddlForm($"D:P(A;;KA;;;{me.User!.Value})(A;;KR;;;BU)", AccessControlSections.Access);
        return s.GetSecurityDescriptorSddlForm(AccessControlSections.Access);
    }

    private static string SddlOf(RegistryKey parent, string name = SharedNumbers.KeyName)
    {
        using RegistryKey key = parent.OpenSubKey(name)!;
        return key.GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorSddlForm(AccessControlSections.Access)
            .Replace("D:PAI(", "D:P(", StringComparison.Ordinal);   // Windows notes that it could have been inherited; it is still protected
    }

    private static void InAHive(Action<RegistryKey> test)
    {
        string path = @"Software\SgcLabs-Tests-" + Guid.NewGuid().ToString("N");
        try
        {
            using RegistryKey hive = Registry.CurrentUser.CreateSubKey(path);
            test(hive);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }

    private static void MakeLink(RegistryKey parent, string name, RegistryKey target)
    {
        const int createLink = 0x2, writeAndCreateLink = 0x20006 | 0x20, link = 6;   // REG_OPTION_CREATE_LINK, KEY_WRITE | KEY_CREATE_LINK, REG_LINK
        int error = NativeMethods.RegCreateKeyExW(parent.Handle, name, 0, null, createLink, writeAndCreateLink, 0, out SafeRegistryHandle handle, out _);
        using (handle)
        {
            if (error != 0) { throw new Win32Exception(error); }
            using WindowsIdentity me = WindowsIdentity.GetCurrent();
            byte[] to = System.Text.Encoding.Unicode.GetBytes(@"\REGISTRY\USER\" + me.User!.Value + target.Name["HKEY_CURRENT_USER".Length..]);
            error = NativeMethods.RegSetValueExW(handle, "SymbolicLinkValue", 0, link, to, to.Length);
            if (error != 0) { throw new Win32Exception(error); }
        }
    }

    /// <summary>Deletes the link itself: a tree deleted through it would take the target's.</summary>
    private static void DeleteLink(RegistryKey parent, string name)
    {
        const int openLink = 0x8, delete = 0x10000;
        int error = NativeMethods.RegOpenKeyExW(parent.Handle, name, openLink, delete, out SafeRegistryHandle handle);
        using (handle)
        {
            if (error != 0) { throw new Win32Exception(error); }
            Assert.Equal(0, NativeMethods.NtDeleteKey(handle));
        }
    }

    private static class NativeMethods
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int RegCreateKeyExW(SafeRegistryHandle key, string subKey, int reserved, string? kind, int options, int access, nint security, out SafeRegistryHandle result, out int disposition);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int RegSetValueExW(SafeRegistryHandle key, string name, int reserved, int kind, byte[] data, int size);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int RegOpenKeyExW(SafeRegistryHandle key, string subKey, int options, int access, out SafeRegistryHandle result);

        [DllImport("ntdll.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int NtDeleteKey(SafeRegistryHandle key);
    }
}
