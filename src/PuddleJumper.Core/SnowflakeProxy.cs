// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Finds the local Snowflake proxy and asks it how it is. The proxy's settings are in a folder only administrators
/// can change (Chappa'ai's setup makes it so); this reads them without following a link, takes the metrics port from
/// them, and reads the proxy's page on 127.0.0.1 only. Every failure is "no reading", never an exception.
/// </summary>
public static class SnowflakeProxy
{
    /// <summary>The Windows service's name.</summary>
    public const string ServiceName = "SgcSnowflake";

    /// <summary>The most a speed limit may be set to, in megabits a second.</summary>
    public const int MostMbit = 10000;

    /// <summary>The name of the speed limit for a service: each service its own, so a test never touches the real one's.</summary>
    public static string SpeedLimitName(string service) => "SgcLabs-" + service;

    /// <summary>The name of the firewall rule that keeps a service's program off the home network (issue #107): each service its own, like the speed limit.</summary>
    public static string HomeNetworkBlockName(string service) => "SgcLabs-" + service + "-HomeNetwork";

    /// <summary>
    /// Where the sharing program may never send (issue #107), in Windows Firewall's own words: the subnets this PC is on (LocalSubnet, which takes in a home
    /// network's public IPv6 subnet when Windows is told it is on-link, but not other subnets of the home, nor the rest of one Windows was given a single address
    /// in), "this network" (0.0.0.0/8), the private ranges of IPv4 (RFC 1918), link-local, shared address space (RFC 6598, used by some VPNs that join home
    /// devices), multicast and broadcast (how devices on a network find each other), and IPv6's unique local, old site-local, link-local, multicast and local-use
    /// NAT64 (RFC 8215) ranges. The people it helps are reached at public addresses, so none of them is lost.
    /// </summary>
    public const string HomeNetworkAddresses = "LocalSubnet,0.0.0.0/8,10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,169.254.0.0/16,100.64.0.0/10,224.0.0.0/4,255.255.255.255,fc00::/7,fec0::/10,fe80::/10,ff00::/8,64:ff9b:1::/48";

    /// <summary>The most a settings file or a metrics page may be before it is refused.</summary>
    internal const int MostConfBytes = 4096, MostPageBytes = 1 << 20;

    /// <summary>
    /// A client for one fetch, whose every connection must be taken by <paramref name="processId"/>: each fetch has its own, so a connection opened for one fetch
    /// is never handed to another fetch that expects another process.
    /// </summary>
    private static HttpClient ClientFor(int processId) => new(new SocketsHttpHandler
    {
        UseProxy = false,                 // the page is on this PC: never through a proxy server
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(2),
        ConnectCallback = (context, cancel) => ConnectToOwnAsync(context, processId, cancel),
        PooledConnectionLifetime = TimeSpan.Zero,   // each fetch its own connection, checked as it is made: never one kept from an earlier fetch
    })
    {
        Timeout = TimeSpan.FromSeconds(4),
    };

    /// <summary>The settings file: %ProgramData%\SGC Labs\Snowflake\snowflake.conf, with ProgramData from Windows' records.</summary>
    public static string ConfPath => Path.Combine(RootPath, "snowflake.conf");

    /// <summary>The proxy's folder: %ProgramData%\SGC Labs\Snowflake, with ProgramData from Windows' records.</summary>
    public static string RootPath => Path.Combine(MachineFolders.Get(MachineFolder.ProgramData), "SGC Labs", "Snowflake");

    /// <summary>
    /// The metrics port a settings file names (1024 to 65535), or null. Read as strictly as the host reads it: the key
    /// at the start of its line, the number in plain digits and nothing else, and the key once.
    /// </summary>
    public static int? ReadMetricsPort(string? confText)
    {
        if (string.IsNullOrEmpty(confText) || confText.Length > MostConfBytes) { return null; }
        int? found = null;
        foreach (string raw in confText.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (!line.StartsWith("MetricsPort=", StringComparison.Ordinal)) { continue; }
            if (found is not null) { return null; }
            string value = line["MetricsPort=".Length..];
            if (value.Length is 0 or > 5 || !value.All(char.IsAsciiDigit)) { return null; }
            int port = int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
            if (port is < 1024 or > 65535) { return null; }
            found = port;
        }
        return found;
    }
    /// <summary>The port in the installed settings file, or null when there is none or it cannot be read safely.</summary>
    public static int? ReadInstalledPort()
    {
        try
        {
            using SafeNode file = SafeFs.OpenRoot(ConfPath, directory: false, SafeAccess.Read);
            return ReadMetricsPort(System.Text.Encoding.ASCII.GetString(SafeFs.ReadAll(file, MostConfBytes)));
        }
        catch (Exception)
        {
            return null;   // whatever goes wrong, the answer is "no port": this is read every few seconds and must never end the app
        }
    }

    /// <summary>
    /// Whether Windows refuses this account a read of the installed settings file: Windows' own "access denied", as when another Windows account set sharing up. A file that is not
    /// there, or any other failure, is not a refusal.
    /// </summary>
    public static bool SettingsRefused() => SettingsRefused(ConfPath);

    /// <summary>Whether Windows refuses this account a read of the file at <paramref name="path"/> (ERROR_ACCESS_DENIED, 5).</summary>
    internal static bool SettingsRefused(string path)
    {
        try
        {
            using SafeNode file = SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
            return false;
        }
        catch (IOException e) when (e.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 5 })
        {
            return true;
        }
        catch (Exception)
        {
            return false;   // missing, or anything else: not a refusal
        }
    }

    /// <summary>
    /// The proxy's reading from 127.0.0.1:<paramref name="port"/>, or null when nothing answers, the answer is not the host's page, or the connection was taken
    /// by any process but <paramref name="processId"/> (the service's own): the page is believed only from the process it is meant to come from.
    /// </summary>
    public static Task<SnowflakeReading?> FetchAsync(int port, int processId, CancellationToken cancel = default) => FetchAsync(port, processId, FetchLimit, cancel);

    /// <summary>The longest the whole fetch, headers and body, may take.</summary>
    internal static readonly TimeSpan FetchLimit = TimeSpan.FromSeconds(4);

    internal static async Task<SnowflakeReading?> FetchAsync(int port, int processId, TimeSpan limit, CancellationToken cancel)
    {
        if (port is < 1024 or > 65535 || processId <= 0) { return null; }
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(limit);   // HttpClient's own timeout ends at the headers; this one covers the body too
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, $"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}/metrics");
            request.Headers.ConnectionClose = true;   // and the connection is not kept for another fetch
            using HttpClient http = ClientFor(processId);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK) { return null; }
            if (response.Content.Headers.ContentLength > MostPageBytes) { return null; }
            using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using MemoryStream page = new();
            byte[] buffer = new byte[16384];
            int read;
            while ((read = await body.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (page.Length + read > MostPageBytes) { return null; }
                page.Write(buffer, 0, read);
            }
            return SnowflakeMetrics.TryParse(System.Text.Encoding.UTF8.GetString(page.GetBuffer(), 0, (int)page.Length), out SnowflakeReading? reading) ? reading : null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException or OperationCanceledException or InvalidOperationException)
        {
            cancel.ThrowIfCancellationRequested();   // a cancel the caller asked for is theirs to see
            return null;
        }
    }

    /// <summary>
    /// Connects to 127.0.0.1 and, before a byte is sent, asks Windows which process took the connection: anything but <paramref name="expected"/> is refused,
    /// so a program that listens beside the proxy, or took its port while it was stopped, is never read as the proxy.
    /// </summary>
    private static async ValueTask<Stream> ConnectToOwnAsync(SocketsHttpConnectionContext context, int expected, CancellationToken cancel)
    {
        if (expected <= 0 || context.DnsEndPoint.Host != "127.0.0.1")
        {
            throw new HttpRequestException("Only the proxy's page on this PC is read.");
        }
        int port = context.DnsEndPoint.Port;
        Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), cancel).ConfigureAwait(false);
            int localPort = ((IPEndPoint)socket.LocalEndPoint!).Port;
            int server = 0;
            for (int look = 0; look < 4 && server == 0; look++)   // Windows lists the connection as soon as it is made; a short wait covers a slow table
            {
                if (look > 0) { await Task.Delay(25, cancel).ConfigureAwait(false); }
                try { server = ProxyListeners.ServerOf(port, localPort); }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidDataException) { server = 0; }
            }
            if (server != expected) { throw new HttpRequestException("The page is not the proxy's own."); }
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The proxy's reading using the installed settings, or null. As set-up does, it believes the page only from the service's own process: the port must
    /// be the service's (<see cref="ProxyListeners.Problem"/>) and the very connection the page is read over must be taken by it.
    /// </summary>
    public static async Task<SnowflakeReading?> ReadAsync(CancellationToken cancel = default) =>
        await Task.Run(OwnPort, CancellationToken.None).ConfigureAwait(false) is { } own   // file and Windows work off the UI thread
            ? await FetchAsync(own.Port, own.ProcessId, cancel).ConfigureAwait(false)
            : null;

    private static (int Port, int ProcessId)? OwnPort() =>
        ReadInstalledPort() is { } port && ServicesProcess(port, new WindowsServiceQuery().Status, ProxyListeners.Read) is { } pid ? (port, pid) : null;

    /// <summary>The service's process when it is what takes connections to <paramref name="port"/> on 127.0.0.1, else null. Windows not saying counts as no.</summary>
    internal static int? ServicesProcess(int port, Func<string, ServiceStatus?> status, Func<IReadOnlyList<TcpListenerEntry>> listeners)
    {
        try
        {
            return status(ServiceName) is { ProcessId: > 0 } service && ProxyListeners.Problem(listeners(), port, service.ProcessId) is null ? service.ProcessId : null;
        }
        catch (Exception)
        {
            return null;   // read every few seconds, and must never end the app
        }
    }
}
