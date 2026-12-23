// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>Which process listens on the proxy's port: the status page counts only when it is the proxy's own (lib/sgc-shared/docs/elevated-helper.md).</summary>
public sealed class ProxyListenersTests
{
    private const string GoodPage = "sgc_snowflake_state{state=\"running\"} 1\nsgc_snowflake_clients 2\n";

    /// <summary>A key file that is never there, so these tests never read this PC's real key or send it to a test page.</summary>
    private static readonly string NoKey = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sgc-tests", "nothing-" + Guid.NewGuid().ToString("N"), "status.key");

    private static WindowsProxyRuntime Runtime(FakePc pc) => new(pc, (_, _) => Task.CompletedTask, NoKey);

    private static byte[] V4Table(params (uint Address, int Port, int Pid)[] rows)
    {
        using MemoryStream bytes = new();
        using BinaryWriter w = new(bytes);
        w.Write(rows.Length);
        foreach ((uint address, int port, int pid) in rows)
        {
            w.Write(2u);                                               // state: listening
            w.Write(address);                                          // as the table holds it: the first octet is the first byte
            w.Write((uint)(((port & 0xff) << 8) | (port >> 8)));      // network order in the low 16 bits
            w.Write(0u);
            w.Write(0u);
            w.Write(pid);
        }
        return bytes.ToArray();
    }

    private static byte[] V6Table(params (IPAddress Address, int Port, int Pid)[] rows)
    {
        using MemoryStream bytes = new();
        using BinaryWriter w = new(bytes);
        w.Write(rows.Length);
        foreach ((IPAddress address, int port, int pid) in rows)
        {
            w.Write(address.GetAddressBytes());
            w.Write(0u);                                               // scope
            w.Write((uint)(((port & 0xff) << 8) | (port >> 8)));
            w.Write(new byte[16]);
            w.Write(0u);
            w.Write(0u);
            w.Write(2u);
            w.Write(pid);
        }
        return bytes.ToArray();
    }

    [Fact]
    public void AnIpv4TableIsReadWithItsPortsAddressesAndOwners()
    {
        byte[] table = V4Table((0x0100007Fu, 23456, 4321), (0u, 80, 4), (0x0101A8C0u, 65535, 99));   // 127.0.0.1, 0.0.0.0, 192.168.1.1
        IReadOnlyList<TcpListenerEntry> rows = ProxyListeners.ParseV4(table);
        Assert.Equal(3, rows.Count);
        Assert.Equal((IPAddress.Loopback, 23456, 4321), (rows[0].Address, rows[0].Port, rows[0].ProcessId));
        Assert.Equal((IPAddress.Any, 80, 4), (rows[1].Address, rows[1].Port, rows[1].ProcessId));
        Assert.Equal((IPAddress.Parse("192.168.1.1"), 65535, 99), (rows[2].Address, rows[2].Port, rows[2].ProcessId));
    }

    [Fact]
    public void AnIpv6TableIsReadWithItsPortsAddressesAndOwners()
    {
        IReadOnlyList<TcpListenerEntry> rows = ProxyListeners.ParseV6(V6Table((IPAddress.IPv6Loopback, 23456, 4321), (IPAddress.IPv6Any, 443, 8)));
        Assert.Equal(2, rows.Count);
        Assert.Equal((IPAddress.IPv6Loopback, 23456, 4321), (rows[0].Address, rows[0].Port, rows[0].ProcessId));
        Assert.Equal((IPAddress.IPv6Any, 443, 8), (rows[1].Address, rows[1].Port, rows[1].ProcessId));
    }

    [Fact]
    public void ATableShorterThanItSaysIsRefusedNotReadPastItsEnd()
    {
        byte[] table = V4Table((0x0100007Fu, 23456, 4321));
        table[0] = 5;   // says five rows, holds one
        Assert.Throws<InvalidDataException>(() => ProxyListeners.ParseV4(table));
        Assert.Throws<InvalidDataException>(() => ProxyListeners.ParseV6(table));
        Assert.Throws<InvalidDataException>(() => ProxyListeners.ParseV4([0xff, 0xff, 0xff, 0xff]));   // a negative count
        Assert.Empty(ProxyListeners.ParseV4([]));
    }

    [Fact]
    public void OnlyTheProxysOwnProcessOnThisPcAloneCounts()
    {
        TcpListenerEntry Row(string address, int port, int pid) => new(IPAddress.Parse(address), port, pid);
        Assert.Null(ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321)], 23456, 4321));
        Assert.Null(ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321), Row("::1", 23456, 4321), Row("0.0.0.0", 9999, 7)], 23456, 4321));   // both loopbacks, and another port is another matter
        Assert.Equal("nothing listens on its port", ProxyListeners.Problem([Row("127.0.0.1", 23457, 4321)], 23456, 4321));
        Assert.Equal("its port is open to more than this PC", ProxyListeners.Problem([Row("0.0.0.0", 23456, 4321)], 23456, 4321));
        Assert.Equal("its port is open to more than this PC", ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321), Row("192.168.1.5", 23456, 4321)], 23456, 4321));
        Assert.Equal("something other than Puddle Jumper listens on its port", ProxyListeners.Problem([Row("127.0.0.1", 23456, 6666)], 23456, 4321));   // another program took the port
        Assert.Equal("something other than Puddle Jumper listens on its port", ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321), Row("127.0.0.1", 23456, 6666)], 23456, 4321));   // or shares its very address
        Assert.Equal("something other than Puddle Jumper listens on its port", ProxyListeners.Problem([Row("127.0.0.1", 23456, 0)], 23456, 0));   // no process id is no proof
        Assert.Equal("something other than Puddle Jumper listens on its port", ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321)], 23456, -1));
        Assert.Equal("something other than Puddle Jumper listens on its port", ProxyListeners.Problem([Row("0.0.0.0", 23456, 6666)], 23456, 4321));   // only another program, on every address
        Assert.Equal("nothing listens on its port", ProxyListeners.Problem([Row("::1", 23456, 4321)], 23456, 4321));   // the proxy, but not where its page is read
    }

    [Fact]
    public void ListenersOnOtherAddressesAreNoProblem()
    {
        // Windows gives a connection to 127.0.0.1 to the listener on exactly that address before one on every address, and another account cannot take the
        // exact address the proxy holds: these programs never get the app's connections, so they must not stop it believing the proxy.
        TcpListenerEntry Row(string address, int port, int pid) => new(IPAddress.Parse(address), port, pid);
        Assert.Null(ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321), Row("0.0.0.0", 23456, 6666)], 23456, 4321));
        Assert.Null(ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321), Row("::", 23456, 6666)], 23456, 4321));
        Assert.Null(ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321), Row("::1", 23456, 6666)], 23456, 4321));
        Assert.Null(ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321), Row("127.0.0.2", 23456, 6666)], 23456, 4321));
        Assert.Null(ProxyListeners.Problem([Row("127.0.0.1", 23456, 4321), Row("192.168.1.5", 23456, 6666)], 23456, 4321));
    }

    [Fact]
    public void TheProcessThatTookAConnectionIsFoundByItsTwoEnds()
    {
        TcpConnectionEntry Row(string local, int localPort, string remote, int remotePort, int pid) => new(IPAddress.Parse(local), localPort, IPAddress.Parse(remote), remotePort, pid);
        TcpConnectionEntry[] rows =
        [
            Row("127.0.0.1", 50000, "127.0.0.1", 23456, 1111),   // the app's own end
            Row("127.0.0.1", 23456, "127.0.0.1", 50000, 4321),   // the end that took it
            Row("127.0.0.1", 23456, "127.0.0.1", 50001, 6666),   // another connection to the same port
            Row("127.0.0.2", 23456, "127.0.0.1", 50002, 7777),
        ];
        Assert.Equal(4321, ProxyListeners.ServerOf(rows, 23456, 50000));
        Assert.Equal(6666, ProxyListeners.ServerOf(rows, 23456, 50001));
        Assert.Equal(0, ProxyListeners.ServerOf(rows, 23456, 50002));   // not on 127.0.0.1
        Assert.Equal(0, ProxyListeners.ServerOf(rows, 23456, 50003));
        Assert.Equal(0, ProxyListeners.ServerOf([.. rows, Row("127.0.0.1", 23456, "127.0.0.1", 50000, 6666)], 23456, 50000));   // two answers are none
    }

    [Fact]
    public void AConnectionTableIsReadRowByRow()
    {
        byte[] table = new byte[4 + 24];
        BitConverter.GetBytes(1).CopyTo(table, 0);
        BitConverter.GetBytes(5u).CopyTo(table, 4);   // established
        IPAddress.Loopback.GetAddressBytes().CopyTo(table, 8);
        table[12] = 0x5B; table[13] = 0xA0;            // 23456
        IPAddress.Parse("127.0.0.1").GetAddressBytes().CopyTo(table, 16);
        table[20] = 0xC3; table[21] = 0x50;            // 50000
        BitConverter.GetBytes(4321).CopyTo(table, 24);
        TcpConnectionEntry row = Assert.Single(ProxyListeners.ParseConnectionsV4(table));
        Assert.Equal(new TcpConnectionEntry(IPAddress.Loopback, 23456, IPAddress.Loopback, 50000, 4321), row);
        Assert.Throws<InvalidDataException>(() => ProxyListeners.ParseConnectionsV4(table[..^1]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WindowsSaysWhichProcessTookAConnection(bool accepted)
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using TcpClient client = new(AddressFamily.InterNetwork);
        await client.ConnectAsync(IPAddress.Loopback, port);
        using TcpClient? taken = accepted ? await listener.AcceptTcpClientAsync() : null;   // and one still waiting to be accepted is the listener's too
        int localPort = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
        Assert.Equal(Environment.ProcessId, ProxyListeners.ServerOf(port, localPort));
    }

    [Fact]
    public void WindowsSaysWhichProcessListensOnAPort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        IReadOnlyList<TcpListenerEntry> all = ProxyListeners.Read();
        TcpListenerEntry mine = Assert.Single(all, l => l.Port == port);
        Assert.Equal(IPAddress.Loopback, mine.Address);
        Assert.Equal(Environment.ProcessId, mine.ProcessId);
        Assert.Null(ProxyListeners.Problem(all, port, Environment.ProcessId));
        Assert.Equal("something other than Puddle Jumper listens on its port", ProxyListeners.Problem(all, port, Environment.ProcessId + 1));
    }

    // A listener open to the network is found as such by the table tests above (0.0.0.0 and a real address). A live one is not opened here:
    // a program that listens beyond the loopback makes Windows ask the person to allow it through the firewall, once for every test host.

    /// <summary>A one-page web server on the loopback, owned by this test's own process.</summary>
    private sealed class Page : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();

        public Page()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(async () =>
            {
                try
                {
                    while (!_stop.IsCancellationRequested)
                    {
                        using TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
                        using NetworkStream stream = client.GetStream();
                        using StreamReader reader = new(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                        while (!string.IsNullOrEmpty(await reader.ReadLineAsync(_stop.Token))) { }
                        byte[] body = Encoding.UTF8.GetBytes(GoodPage);
                        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"), _stop.Token);
                        await stream.WriteAsync(body, _stop.Token);
                    }
                }
                catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or IOException or SocketException)
                {
                    // the test is over
                }
            });
        }

        public int Port { get; }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _stop.Dispose();
        }
    }

    [Fact]
    public async Task SetupWaitAcceptsOwnPageButFlagsAForeignOne()
    {
        using Page page = new();
        FakePc own = new() { ServiceState = "RUNNING", Pid = Environment.ProcessId };
        Assert.Equal(string.Empty, await Runtime(own).WaitUpAsync("Chappaai", page.Port, TimeSpan.FromSeconds(5), CancellationToken.None));
        FakePc other = new() { ServiceState = "RUNNING", Pid = Environment.ProcessId + 1 };   // the page answers, but not from the service's process
        Assert.Equal("something other than Puddle Jumper listens on its port", await Runtime(other).WaitUpAsync("Chappaai", page.Port, TimeSpan.FromMilliseconds(300), CancellationToken.None));
    }

    [Fact]
    public async Task SetupWaitAcceptsPausedButNotStopped()
    {
        using Page page = new();
        FakePc paused = new() { ServiceState = "PAUSED", Pid = Environment.ProcessId };   // sharing is paused: the process still runs and its page still answers
        Assert.Equal(string.Empty, await Runtime(paused).WaitUpAsync("Chappaai", page.Port, TimeSpan.FromSeconds(5), CancellationToken.None));
        FakePc pausedOther = new() { ServiceState = "PAUSED", Pid = Environment.ProcessId + 1 };   // a paused service still must own the page
        Assert.Equal("something other than Puddle Jumper listens on its port", await Runtime(pausedOther).WaitUpAsync("Chappaai", page.Port, TimeSpan.FromMilliseconds(300), CancellationToken.None));
        FakePc stopped = new() { ServiceState = "STOPPED", Pid = Environment.ProcessId };
        Assert.Equal("the service is stopped", await Runtime(stopped).WaitUpAsync("Chappaai", page.Port, TimeSpan.FromMilliseconds(300), CancellationToken.None));
    }

    [Fact]
    public async Task StatusReaderIgnoresAPageFromAnotherProcess()
    {
        using Page page = new();
        ProxyStatusReader reader = new(NoKey);
        Assert.NotNull(await reader.ReadAsync(page.Port, Environment.ProcessId, CancellationToken.None));
        Assert.Null(await reader.ReadAsync(page.Port, Environment.ProcessId + 1, CancellationToken.None));   // a good page from a program that is not the proxy
        Assert.Null(await reader.ReadAsync(page.Port, 0, CancellationToken.None));
    }

    [Fact]
    public void TheWindowsReadingBelievesOnlyTheServicesOwnProcess()
    {
        Func<string, ServiceStatus?> running = name => name == SnowflakeProxy.ServiceName ? new ServiceStatus(4, 7654) : null;
        Func<IReadOnlyList<TcpListenerEntry>> ours = () => [new(IPAddress.Loopback, 10000, 7654)];
        Assert.Equal(7654, SnowflakeProxy.ServicesProcess(10000, running, ours));
        Assert.Null(SnowflakeProxy.ServicesProcess(10000, running, () => [new(IPAddress.Loopback, 10000, 99)]));   // another program has the port
        Assert.Null(SnowflakeProxy.ServicesProcess(10000, running, () => []));
        Assert.Null(SnowflakeProxy.ServicesProcess(10000, _ => null, ours));
        Assert.Null(SnowflakeProxy.ServicesProcess(10000, _ => new ServiceStatus(1, 0), ours));   // stopped: no process to believe
        Assert.Null(SnowflakeProxy.ServicesProcess(10000, _ => throw new System.ComponentModel.Win32Exception(5), ours));
        Assert.Null(SnowflakeProxy.ServicesProcess(10000, running, () => throw new InvalidDataException()));
    }

    [Fact]
    public async Task SettingsChangeAsksOnlyAboutTheServicePid()
    {
        FakePc pc = new() { ServiceState = "RUNNING", Pid = 7654, Source = EventSourceKind.Own, Answer = string.Empty };
        string root = @"C:\ProgramData\SGC Labs\Snowflake";
        pc.ImagePath = SnowflakeLayout.ImagePath(root);
        pc.Sddl = ServiceSddl.WithUser(FakePc.Original, FakePc.UserSid, grant: true, ServiceSddl.StartStopPauseRights);   // set up by this person
        SnowflakeSettings settings = new(10, 10000, 0, 1, true, Enabled: true);
        pc.Create(root, FakePc.ServiceSid, FakePc.UserSid, new Dictionary<string, byte[]>
        {
            [SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(settings)),
            [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(SnowflakeLayout.Marker(SnowflakeProxy.ServiceName, DateTime.UtcNow, FakePc.ExeSha)),
        });
        SnowflakeSettingsChange change = new(pc, pc, pc, pc, pc, root, pc, pc, delay: (_, _) => Task.CompletedTask);
        ElevatedResult result = await ElevatedRunner.RunAsync(change, new ElevatedRequest(change.Name, new Dictionary<string, System.Text.Json.JsonElement> { ["userSid"] = System.Text.Json.JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = System.Text.Json.JsonSerializer.SerializeToElement(20) }, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(result.Done, result.Reason);
        Assert.NotEmpty(pc.StatusAskedForPids);
        Assert.All(pc.StatusAskedForPids, p => Assert.Equal(7654, p));
    }
}
