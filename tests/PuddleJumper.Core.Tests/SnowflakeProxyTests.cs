// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>Finding the Snowflake proxy's port and reading its page on 127.0.0.1.</summary>
public sealed class SnowflakeProxyTests
{
    [Fact]
    public void OnlyWindowsAccessDeniedIsARefusalOfTheSettings()
    {
        using TestFolder folder = new();
        string file = folder.MakeFile("snowflake.conf", "MetricsPort=2000\n");
        FileInfo info = new(file);
        try
        {
            Assert.False(SnowflakeProxy.SettingsRefused(file));                                  // readable
            Assert.False(SnowflakeProxy.SettingsRefused(folder.Combine("missing.conf")));   // not there
            System.Security.AccessControl.FileSecurity closed = new();
            closed.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);         // no one but its owner may change it back
            info.SetAccessControl(closed);
            Assert.True(WithoutPrivileges.Run(() => SnowflakeProxy.SettingsRefused(file)));   // as the app asks: with no Backup privilege
        }
        finally
        {
            System.Security.AccessControl.FileSecurity open = new();
            open.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);         // the folder's access again, so the file can be deleted
            info.SetAccessControl(open);
        }
    }

    private const string GoodPage = "sgc_snowflake_state{state=\"running\"} 1\nsgc_snowflake_clients 2\n";

    /// <summary>The servers here run in the test's own process, so that is the process a fetch must find at the other end.</summary>
    private static readonly int Me = Environment.ProcessId;

    /// <summary>A key file that is never there, so a test never reads this PC's real key.</summary>
    private static readonly string NoKey = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sgc-tests", "nothing-" + Guid.NewGuid().ToString("N"), "status.key");

    private const string KeyA = "00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff";
    private const string KeyB = "ffeeddccbbaa99887766554433221100ffeeddccbbaa99887766554433221100";

    /// <summary>Fetches as the app does, with the key read from <paramref name="keyPath"/> (by default, no key file).</summary>
    private static Task<SnowflakeReading?> Fetch(int port, int processId, string? keyPath = null, CancellationToken cancel = default) =>
        SnowflakeProxy.FetchAsync(port, processId, keyPath ?? NoKey, SnowflakeProxy.FetchLimit, cancel);

    /// <summary>A key file in a new test folder in the profile holding <paramref name="content"/>; the folder is deleted with it.</summary>
    private sealed class KeyFile : IDisposable
    {
        private readonly TestFolder _folder = new();

        public KeyFile(string content)
        {
            Path = _folder.Combine("status.key");
            File.WriteAllText(Path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        public string Path { get; }

        public void Dispose() => _folder.Dispose();
    }

    /// <summary>
    /// Takes every right on <paramref name="path"/> away from this account until the result is disposed. Disposing it gives the file its
    /// folder's rights again: an empty list that is not protected takes them from the folder. Writing back the list read before would not, as
    /// .NET writes no part of a list it read and did not change.
    /// </summary>
    private static Reopen ShutToThisAccount(string path)
    {
        FileInfo info = new(path);
        System.Security.AccessControl.FileSecurity shut = new();
        shut.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);   // no one but its owner may change it back
        info.SetAccessControl(shut);
        return new Reopen(info);
    }

    private sealed class Reopen(FileInfo info) : IDisposable
    {
        public void Dispose()
        {
            System.Security.AccessControl.FileSecurity inherit = new();
            inherit.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
            info.SetAccessControl(inherit);
        }
    }

    [Fact]
    public void TheKeyIsInTheProxysDataFolder()
    {
        Assert.Equal(Path.Combine(SnowflakeProxy.RootPath, "data", "status.key"), SnowflakeProxy.StatusKeyPath);
    }

    [Fact]
    public void AKeyIsSixtyFourLowerCaseHexCharacters()
    {
        using KeyFile good = new(KeyA);
        Assert.Equal(KeyA, SnowflakeProxy.ReadStatusKey(good.Path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("00112233445566778899aabbccddeeff00112233445566778899aabbccddeef")]      // one short
    [InlineData("00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff0")]    // one over
    [InlineData("00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF")]     // upper case
    [InlineData("00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff\n")]   // a line end
    [InlineData(" 0112233445566778899aabbccddeeff00112233445566778899aabbccddeeff")]
    [InlineData("g0112233445566778899aabbccddeeff00112233445566778899aabbccddeeff")]
    public void AKeyFileThatIsNotExactlyAKeyIsNoKey(string content)
    {
        using KeyFile bad = new(content);
        Assert.Null(SnowflakeProxy.ReadStatusKey(bad.Path));
    }

    [Fact]
    public void ALargeKeyFileIsNoKey()
    {
        using KeyFile big = new(KeyA + new string('0', 1 << 20));
        Assert.Null(SnowflakeProxy.ReadStatusKey(big.Path));
    }

    [Fact]
    public void AMissingKeyFileOrAFolderInItsPlaceIsNoKey()
    {
        Assert.Null(SnowflakeProxy.ReadStatusKey(NoKey));
        using TestFolder folder = new();
        Assert.Null(SnowflakeProxy.ReadStatusKey(folder.MakeDirectory("status.key")));
    }

    [Fact]
    public void TheKeyIsReadFromTheDataFolderOfTheProxy()
    {
        string root = Path.Combine("D:", "Elsewhere", "Snowflake");
        Assert.Equal(Path.Combine(root, "data", "status.key"), SnowflakeProxy.StatusKeyIn(root));
        Assert.Equal(SnowflakeProxy.StatusKeyIn(SnowflakeProxy.RootPath), SnowflakeProxy.StatusKeyPath);
    }

    [Fact]
    public void AKeyFileThisAccountMayNotReadIsNoKey()
    {
        using KeyFile key = new(KeyA);
        using (ShutToThisAccount(key.Path))
        {
            Assert.True(WithoutPrivileges.Run(() => SnowflakeProxy.SettingsRefused(key.Path)));   // Windows refuses this account
            Assert.Null(WithoutPrivileges.Run(() => SnowflakeProxy.ReadStatusKey(key.Path)));
        }
        Assert.Equal(KeyA, SnowflakeProxy.ReadStatusKey(key.Path));   // and reads it once it may again
    }

    [Fact]
    public void RefusalsAreCheckedAsThisAccountWithNoPrivileges()
    {
        string me = WindowsIdentity.GetCurrent().User!.Value;
        Assert.Equal(me, WithoutPrivileges.Run(() => WindowsIdentity.GetCurrent().User!.Value));
        Assert.False(WithoutPrivileges.Run(() => WithoutPrivileges.Enabled("SeBackupPrivilege")));
    }

    [ElevatedFact]
    public void AnElevatedProcessWithTheBackupPrivilegeOnReadsAShutFile()
    {
        // Why the refusals above are checked without privileges: an elevated test that sets sharing up switches the Backup privilege on
        // for the whole process, and with it Windows grants reading any file opened with backup semantics, whatever its permissions say.
        SafeFs.EnablePrivileges();
        Assert.True(WithoutPrivileges.Enabled("SeBackupPrivilege"));
        using KeyFile key = new(KeyA);
        using (ShutToThisAccount(key.Path))
        {
            Assert.Equal(KeyA, SnowflakeProxy.ReadStatusKey(key.Path));
            Assert.False(SnowflakeProxy.SettingsRefused(key.Path));
            Assert.Null(WithoutPrivileges.Run(() => SnowflakeProxy.ReadStatusKey(key.Path)));
            Assert.True(WithoutPrivileges.Run(() => SnowflakeProxy.SettingsRefused(key.Path)));
        }
    }

    [Fact]
    public void AKeyFileHeldShutByAnotherIsNoKey()
    {
        using KeyFile key = new(KeyA);
        using (FileStream held = new(key.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(SnowflakeProxy.ReadStatusKey(key.Path));
        }
        Assert.Equal(KeyA, SnowflakeProxy.ReadStatusKey(key.Path));
    }

    [Fact]
    public async Task TheKeyIsSentInTheAuthorizationHeaderAndNeverInTheAddress()
    {
        using KeyFile key = new(KeyA);
        using Server server = new(GoodPage);
        Assert.NotNull(await Fetch(server.Port, Me, key.Path));
        Assert.Equal("Bearer " + KeyA, server.Authorization);
        Assert.Equal("GET /metrics HTTP/1.1", server.FirstLine);
        Assert.DoesNotContain(KeyA, server.FirstLine, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoKeyNoHeaderIsSent()
    {
        using Server server = new(GoodPage);
        Assert.NotNull(await Fetch(server.Port, Me));   // a page that asks for no key is still read
        Assert.Equal("GET /metrics HTTP/1.1", server.FirstLine);
        Assert.Null(server.Authorization);
    }

    [Fact]
    public async Task TheKeyIsNeverSentToAProcessThatIsNotTheService()
    {
        using KeyFile key = new(KeyA);
        using Server server = new(GoodPage);
        Assert.Null(await Fetch(server.Port, Me + 1, key.Path));
        Assert.Equal(string.Empty, server.FirstLine);   // refused before a byte was sent
        Assert.Null(server.Authorization);
    }

    [Fact]
    public async Task APageThatNeedsTheKeyIsReadOnlyWithTheRightOne()
    {
        using Server server = new(GoodPage, requireKey: KeyA);
        using KeyFile right = new(KeyA), wrong = new(KeyB), malformed = new("not a key");
        Assert.NotNull(await Fetch(server.Port, Me, right.Path));
        Assert.Null(await Fetch(server.Port, Me, wrong.Path));
        Assert.Null(await Fetch(server.Port, Me, malformed.Path));
        Assert.Null(await Fetch(server.Port, Me));   // no key file
        Assert.Null(server.Authorization);            // and then no header was sent
        using (ShutToThisAccount(right.Path))
        {
            Assert.Null(await WithoutPrivileges.RunAsync(() => Fetch(server.Port, Me, right.Path)));   // a key file this account may not read
        }
        Assert.NotNull(await Fetch(server.Port, Me, right.Path));   // the key is read again for each fetch
    }

    [Fact]
    public async Task APageServedByAnyProcessButTheOneNamedIsNoReading()
    {
        using Server server = new(GoodPage);
        Assert.Null(await Fetch(server.Port, Me + 1));
        Assert.Equal(string.Empty, server.FirstLine);   // refused before a byte was sent
        Assert.Null(await Fetch(server.Port, 0));
        Assert.Null(await Fetch(server.Port, -1));
    }

    [Fact]
    public async Task EachFetchIsCheckedOnItsOwnConnection()
    {
        using Server server = new(GoodPage);
        Assert.NotNull(await Fetch(server.Port, Me));
        Assert.Null(await Fetch(server.Port, Me + 1));   // a connection kept from the first fetch would skip the check
        Assert.NotNull(await Fetch(server.Port, Me));
    }

    [Theory]
    [InlineData("Capacity=20\nMetricsPort=23456\nCapGB=100\n", 23456)]
    [InlineData("# comment\r\nMetricsPort=1024\r\n", 1024)]
    [InlineData("MetricsPort=65535", 65535)]
    public void ThePortIsTakenFromTheSettings(string conf, int port)
    {
        Assert.Equal(port, SnowflakeProxy.ReadMetricsPort(conf));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Capacity=20\n")]
    [InlineData("MetricsPort=1023")]
    [InlineData("MetricsPort=65536")]
    [InlineData("MetricsPort=")]
    [InlineData("MetricsPort=+2000")]
    [InlineData("MetricsPort=2e3")]
    [InlineData("MetricsPort=٢٠٠٠")]       // Arabic-Indic digits
    [InlineData("MetricsPort=123456")]
    [InlineData("metricsport=2000")]
    [InlineData("  MetricsPort=2000\n")]                      // the host refuses a key that does not start its line
    [InlineData("MetricsPort=2000 \n")]
    [InlineData("MetricsPort=2000\nMetricsPort=2001\n")]      // and a key given twice
    public void APortThatIsMissingOrNotPlainDigitsInRangeIsNull(string? conf)
    {
        Assert.Null(SnowflakeProxy.ReadMetricsPort(conf));
    }

    [Fact]
    public void ASettingsFileOverTheLimitIsNotRead()
    {
        Assert.Null(SnowflakeProxy.ReadMetricsPort("MetricsPort=2000\n" + new string('#', SnowflakeProxy.MaxConfBytes)));
    }

    [Fact]
    public void TheSettingsFileIsUnderProgramData()
    {
        Assert.Equal(Path.Combine(MachineFolders.Get(MachineFolder.ProgramData), "SGC Labs", "Snowflake", "snowflake.conf"), SnowflakeProxy.ConfPath);
    }

    [Fact]
    public void WithNoSetupOnThisPcThereIsNoPortAndNoReading()
    {
        if (File.Exists(SnowflakeProxy.ConfPath)) { return; }   // a real proxy is set up here: not a case to test
        Assert.Null(SnowflakeProxy.ReadInstalledPort());
    }

    [Fact]
    public async Task APageFromTheHostIsAReading()
    {
        using Server server = new(GoodPage);
        SnowflakeReading? r = await Fetch(server.Port, Me);
        Assert.NotNull(r);
        Assert.Equal(ProxyState.Running, r.State);
        Assert.Equal(2, r.ClientsNow);
        Assert.Equal("GET /metrics HTTP/1.1", server.FirstLine);
        Assert.Equal("127.0.0.1:" + server.Port, server.HostHeader);
    }

    [Fact]
    public async Task ADifferentPageIsNoReading()
    {
        using Server server = new("tor_relay_traffic_bytes_total 5\n");
        Assert.Null(await Fetch(server.Port, Me));
    }

    [Fact]
    public async Task AnErrorAnswerAndARedirectAreNoReading()
    {
        using Server error = new(GoodPage, "500 Internal Server Error");
        Assert.Null(await Fetch(error.Port, Me));
        using Server target = new(GoodPage);   // a redirect that was followed would land on a good page
        using Server redirect = new(GoodPage, "302 Found", $"Location: http://127.0.0.1:{target.Port}/metrics\r\n");
        Assert.Null(await Fetch(redirect.Port, Me));
        Assert.Equal(string.Empty, target.FirstLine);   // and the second server was never asked
    }

    [Fact]
    public async Task APageOverTheLimitIsNoReading()
    {
        using Server big = new(GoodPage + new string('#', SnowflakeProxy.MaxPageBytes));
        Assert.Null(await Fetch(big.Port, Me));
    }

    [Fact]
    public async Task ALongPageOfUnknownLengthIsStoppedMidRead()
    {
        using Server big = new(GoodPage + new string('#', SnowflakeProxy.MaxPageBytes), noLength: true);
        Assert.Null(await Fetch(big.Port, Me));
    }

    [Fact]
    public async Task ABodyThatStallsIsGivenUpOnAtTheTimeLimit()
    {
        using Server stalled = new(GoodPage, stallBody: true);
        DateTime start = DateTime.UtcNow;
        Assert.Null(await SnowflakeProxy.FetchAsync(stalled.Port, Me, NoKey, TimeSpan.FromMilliseconds(600), CancellationToken.None));
        Assert.True(DateTime.UtcNow - start < TimeSpan.FromSeconds(3), "the limit covers the body as well as the headers");
    }

    [Fact]
    public async Task NothingListeningIsNoReadingNotAnException()
    {
        int port;
        using (TcpListener free = new(IPAddress.Loopback, 0)) { free.Start(); port = ((IPEndPoint)free.LocalEndpoint).Port; }
        Assert.Null(await Fetch(port, Me));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(80)]
    [InlineData(70000)]
    public async Task APortOutOfRangeIsNeverTried(int port)
    {
        Assert.Null(await Fetch(port, Me));
    }

    [Fact]
    public async Task ACancelTheCallerAskedForIsSeen()
    {
        using Server slow = new(GoodPage, delayMs: 3000);
        using CancellationTokenSource cancel = new(200);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Fetch(slow.Port, Me, cancel: cancel.Token));
    }

    /// <summary>A one-page HTTP server on 127.0.0.1, answering any number of requests until disposed.</summary>
    private sealed class Server : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly string _page, _status, _extra;
        private readonly int _delayMs;

        private readonly bool _noLength, _stallBody;

        private readonly string? _requireKey;

        public Server(string page, string status = "200 OK", string extra = "", int delayMs = 0, bool noLength = false, bool stallBody = false, string? requireKey = null)
        {
            (_page, _status, _extra, _delayMs, _noLength, _stallBody, _requireKey) = (page, status, extra, delayMs, noLength, stallBody, requireKey);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(Loop);
        }

        public int Port { get; }

        public string FirstLine { get; private set; } = string.Empty;

        public string HostHeader { get; private set; } = string.Empty;

        /// <summary>The last request's Authorization header, or null when it sent none.</summary>
        public string? Authorization { get; private set; }

        private async Task Loop()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    using TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    try { await Answer(client); }
                    catch (Exception e) when (e is IOException or SocketException) { }   // that client went away: wait for the next
                }
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or IOException or SocketException)
            {
                // the test is over
            }
        }

        private async Task Answer(TcpClient client)
        {
            using NetworkStream stream = client.GetStream();
            using StreamReader reader = new(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
            string first = await reader.ReadLineAsync(_stop.Token) ?? string.Empty;
            if (first.Length == 0) { return; }   // closed before asking anything
            FirstLine = first;
            Authorization = null;
            string? line;
            while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync(_stop.Token)))
            {
                if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) { HostHeader = line[5..].Trim(); }
                if (line.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase)) { Authorization = line["Authorization:".Length..].Trim(); }
            }
            if (_delayMs > 0) { await Task.Delay(_delayMs, _stop.Token); }
            if (_requireKey is not null && Authorization != "Bearer " + _requireKey)
            {
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nContent-Type: text/plain\r\nContent-Length: 10\r\nConnection: close\r\n\r\nforbidden\n"), _stop.Token);
                return;
            }
            byte[] body = Encoding.UTF8.GetBytes(_page);
            string length = _noLength ? string.Empty : $"Content-Length: {(_stallBody ? body.Length + 100000 : body.Length)}\r\n";
            byte[] head = Encoding.ASCII.GetBytes($"HTTP/1.1 {_status}\r\nContent-Type: text/plain\r\n{_extra}{length}Connection: close\r\n\r\n");
            await stream.WriteAsync(head, _stop.Token);
            await stream.WriteAsync(body, _stop.Token);
            if (_stallBody) { await Task.Delay(Timeout.Infinite, _stop.Token); }   // the rest of the body never comes
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _stop.Dispose();
        }
    }
}
