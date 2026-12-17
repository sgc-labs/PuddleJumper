// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>Finding the Snowflake proxy's port and reading its page on 127.0.0.1 (issue #36).</summary>
public sealed class SnowflakeProxyTests
{
    [Fact]
    public void OnlyWindowsAccessDeniedIsARefusalOfTheSettings()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pj-refused-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "snowflake.conf");
        File.WriteAllText(file, "MetricsPort=2000\n");
        FileInfo info = new(file);
        System.Security.AccessControl.FileSecurity open = info.GetAccessControl();
        try
        {
            Assert.False(SnowflakeProxy.SettingsRefused(file));                                  // readable
            Assert.False(SnowflakeProxy.SettingsRefused(Path.Combine(folder, "missing.conf")));   // not there
            System.Security.AccessControl.FileSecurity closed = new();
            closed.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);         // no one but its owner may change it back
            info.SetAccessControl(closed);
            Assert.True(SnowflakeProxy.SettingsRefused(file));
        }
        finally
        {
            info.SetAccessControl(open);
            Directory.Delete(folder, recursive: true);
        }
    }

    private const string GoodPage = "sgc_snowflake_state{state=\"running\"} 1\nsgc_snowflake_clients 2\n";

    /// <summary>The servers here run in the test's own process, so that is the process a fetch must find at the other end.</summary>
    private static readonly int Me = Environment.ProcessId;

    [Fact]
    public async Task APageServedByAnyProcessButTheOneNamedIsNoReading()
    {
        using Server server = new(GoodPage);
        Assert.Null(await SnowflakeProxy.FetchAsync(server.Port, Me + 1));
        Assert.Equal(string.Empty, server.FirstLine);   // refused before a byte was sent
        Assert.Null(await SnowflakeProxy.FetchAsync(server.Port, 0));
        Assert.Null(await SnowflakeProxy.FetchAsync(server.Port, -1));
    }

    [Fact]
    public async Task EachFetchIsCheckedOnItsOwnConnection()
    {
        using Server server = new(GoodPage);
        Assert.NotNull(await SnowflakeProxy.FetchAsync(server.Port, Me));
        Assert.Null(await SnowflakeProxy.FetchAsync(server.Port, Me + 1));   // a connection kept from the first fetch would skip the check
        Assert.NotNull(await SnowflakeProxy.FetchAsync(server.Port, Me));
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
        Assert.Null(SnowflakeProxy.ReadMetricsPort("MetricsPort=2000\n" + new string('#', SnowflakeProxy.MostConfBytes)));
    }

    [Fact]
    public void TheSettingsFileIsUnderProgramDataFromWindowsRecords()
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
        SnowflakeReading? r = await SnowflakeProxy.FetchAsync(server.Port, Me);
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
        Assert.Null(await SnowflakeProxy.FetchAsync(server.Port, Me));
    }

    [Fact]
    public async Task AnErrorAnswerAndARedirectAreNoReading()
    {
        using Server error = new(GoodPage, "500 Internal Server Error");
        Assert.Null(await SnowflakeProxy.FetchAsync(error.Port, Me));
        using Server target = new(GoodPage);   // a redirect that was followed would land on a good page
        using Server redirect = new(GoodPage, "302 Found", $"Location: http://127.0.0.1:{target.Port}/metrics\r\n");
        Assert.Null(await SnowflakeProxy.FetchAsync(redirect.Port, Me));
        Assert.Equal(string.Empty, target.FirstLine);   // and the second server was never asked
    }

    [Fact]
    public async Task APageOverTheLimitIsNoReading()
    {
        using Server big = new(GoodPage + new string('#', SnowflakeProxy.MostPageBytes));
        Assert.Null(await SnowflakeProxy.FetchAsync(big.Port, Me));
    }

    [Fact]
    public async Task APageOfUnknownLengthOverTheLimitIsStoppedWhileItIsRead()
    {
        using Server big = new(GoodPage + new string('#', SnowflakeProxy.MostPageBytes), noLength: true);
        Assert.Null(await SnowflakeProxy.FetchAsync(big.Port, Me));
    }

    [Fact]
    public async Task ABodyThatStallsIsGivenUpOnAtTheTimeLimit()
    {
        using Server stalled = new(GoodPage, stallBody: true);
        DateTime start = DateTime.UtcNow;
        Assert.Null(await SnowflakeProxy.FetchAsync(stalled.Port, Me, TimeSpan.FromMilliseconds(600), CancellationToken.None));
        Assert.True(DateTime.UtcNow - start < TimeSpan.FromSeconds(3), "the limit covers the body as well as the headers");
    }

    [Fact]
    public async Task NothingListeningIsNoReadingNotAnException()
    {
        int port;
        using (TcpListener free = new(IPAddress.Loopback, 0)) { free.Start(); port = ((IPEndPoint)free.LocalEndpoint).Port; }
        Assert.Null(await SnowflakeProxy.FetchAsync(port, Me));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(80)]
    [InlineData(70000)]
    public async Task APortOutOfRangeIsNeverTried(int port)
    {
        Assert.Null(await SnowflakeProxy.FetchAsync(port, Me));
    }

    [Fact]
    public async Task ACancelTheCallerAskedForIsSeen()
    {
        using Server slow = new(GoodPage, delayMs: 3000);
        using CancellationTokenSource cancel = new(200);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SnowflakeProxy.FetchAsync(slow.Port, Me, cancel.Token));
    }

    /// <summary>A one-page HTTP server on 127.0.0.1, answering any number of requests until disposed.</summary>
    private sealed class Server : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly string _page, _status, _extra;
        private readonly int _delayMs;

        private readonly bool _noLength, _stallBody;

        public Server(string page, string status = "200 OK", string extra = "", int delayMs = 0, bool noLength = false, bool stallBody = false)
        {
            (_page, _status, _extra, _delayMs, _noLength, _stallBody) = (page, status, extra, delayMs, noLength, stallBody);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(Loop);
        }

        public int Port { get; }

        public string FirstLine { get; private set; } = string.Empty;

        public string HostHeader { get; private set; } = string.Empty;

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
            string? line;
            while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync(_stop.Token)))
            {
                if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) { HostHeader = line[5..].Trim(); }
            }
            if (_delayMs > 0) { await Task.Delay(_delayMs, _stop.Token); }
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
