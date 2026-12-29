// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Finds the local Snowflake proxy and asks it how it is, on 127.0.0.1 only. Its settings are in a folder only administrators can change,
/// and are read without following a link. A failure gives no reading instead of an exception.
/// </summary>
public static class SnowflakeProxy
{
    public const string ServiceName = "SgcSnowflake";

    public const int MaxMbit = 10000;

    /// <summary>Each service has its own, so a test never touches the real one's.</summary>
    public static string SpeedLimitName(string service) => "SgcLabs-" + service;

    /// <summary>
    /// What an earlier version's Windows speed limit still holds sharing to; 0 when there is none, when the name is another program's, and
    /// on Windows Home, which never applies one. When Windows does not say, throws what
    /// <see cref="WindowsSpeedLimits.IsLookupFailure"/> knows.
    /// </summary>
    public static int OldSpeedMbit(ISpeedLimits limits, bool home)
    {
        if (home) { return 0; }
        OldSpeedLimit old = new(limits, ServiceName, RootPath, () => false);
        return old.Counts(old.Find());
    }

    /// <summary>The lower of the program's own limit and an old one that Windows may still hold, where 0 is none.</summary>
    public static int SpeedInForce(int programMbit, int oldMbit) => OldSpeedLimit.Lower(programMbit, oldMbit);

    /// <summary>The firewall rule that keeps the program off the home network. Each service has its own.</summary>
    public static string HomeNetworkBlockName(string service) => "SgcLabs-" + service + "-HomeNetwork";

    /// <summary>
    /// Where the sharing program may never send to, in Windows Firewall's words. LocalSubnet misses other home subnets, and the rest of
    /// a network where Windows got a single address. So the list adds 0.0.0.0/8, private IPv4 (RFC 1918), link-local, shared address space
    /// (RFC 6598, used by some VPNs), multicast, broadcast, and IPv6 unique local, site-local, link-local, multicast and local-use NAT64
    /// (RFC 8215). Still open: a public IPv6 home subnet that Windows was not told is on-link. The people served use public addresses, so
    /// the list loses none of them.
    /// </summary>
    public const string HomeNetworkAddresses = "LocalSubnet,0.0.0.0/8,10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,169.254.0.0/16,100.64.0.0/10,224.0.0.0/4,255.255.255.255,fc00::/7,fec0::/10,fe80::/10,ff00::/8,64:ff9b:1::/48";

    /// <summary>Anything larger is refused.</summary>
    internal const int MaxConfBytes = 4096, MaxPageBytes = 1 << 20;

    /// <summary>One client for each fetch, so a pooled connection is never used for a fetch that expects a different process.</summary>
    private static HttpClient ClientFor(int processId) => new(new SocketsHttpHandler
    {
        UseProxy = false,                 // the page is on this PC: never through a proxy server
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(2),
        ConnectCallback = (context, cancel) => ConnectToOwnAsync(context, processId, cancel),
        PooledConnectionLifetime = TimeSpan.Zero,
    })
    {
        Timeout = TimeSpan.FromSeconds(4),
    };

    public static string ConfPath => Path.Join(RootPath, "snowflake.conf");

    /// <summary>%ProgramData%\SGC Labs\Snowflake, with ProgramData from Windows' records, not from the environment.</summary>
    public static string RootPath => Path.Join(MachineFolders.Get(MachineFolder.ProgramData), "SGC Labs", "Snowflake");

    /// <summary>
    /// The status page answers only a request that carries this key. The proxy makes a new one at each start, in its data folder, which
    /// only administrators, the system, the service and the account that set sharing up can read.
    /// </summary>
    public static string StatusKeyPath => StatusKeyIn(RootPath);

    /// <param name="root">The folder of the proxy's snowflake.conf.</param>
    public static string StatusKeyIn(string root) => Path.Join(root, "data", StatusKeyName);

    internal const string StatusKeyName = "status.key";

    /// <summary>32 random bytes as lower-case hex.</summary>
    internal const int StatusKeyLength = 64;

    /// <summary>
    /// Null when it is missing, cannot be read (another account set sharing up), or is not exactly
    /// <see cref="StatusKeyLength"/> lower-case hex characters.
    /// </summary>
    internal static string? ReadStatusKey(string path)
    {
        try
        {
            using SafeNode file = SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
            byte[] bytes = SafeFs.ReadAll(file, StatusKeyLength);
            return bytes.Length == StatusKeyLength && bytes.All(b => b is >= (byte)'0' and <= (byte)'9' or >= (byte)'a' and <= (byte)'f')
                ? System.Text.Encoding.ASCII.GetString(bytes)
                : null;
        }
        catch (Exception)
        {
            return null;   // whatever goes wrong, the answer is "no key": the page then answers no reading, and the window says so
        }
    }

    /// <summary>
    /// Null when there is no port from 1024 to 65535. As strict as the proxy: the key at the start of a line, only once,
    /// and plain digits.
    /// </summary>
    public static int? ReadMetricsPort(string? confText)
    {
        if (string.IsNullOrEmpty(confText) || confText.Length > MaxConfBytes) { return null; }
        int? found = null;
        foreach (string line in confText.Split('\n').Select(raw => raw.TrimEnd('\r')))
        {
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
    /// <summary>Null when there is no settings file or it cannot be read safely.</summary>
    public static int? ReadInstalledPort()
    {
        try
        {
            using SafeNode file = SafeFs.OpenRoot(ConfPath, directory: false, SafeAccess.Read);
            return ReadMetricsPort(System.Text.Encoding.ASCII.GetString(SafeFs.ReadAll(file, MaxConfBytes)));
        }
        catch (Exception)
        {
            return null;   // whatever goes wrong, the answer is "no port": this is read every few seconds and must never end the app
        }
    }

    /// <summary>
    /// Whether Windows denies this account a read of the settings file, as when another Windows account set up sharing. A missing file or
    /// any other failure is not a refusal.
    /// </summary>
    public static bool SettingsRefused() => SettingsRefused(ConfPath);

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
    /// Whether the settings file is gone from a folder that is there, or is no settings file. False when it cannot be told.
    /// </summary>
    public static bool SettingsDamaged() => SettingsDamaged(RootPath);

    internal static bool SettingsDamaged(string root)
    {
        try
        {
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            try
            {
                using SafeNode file = SafeFs.OpenChild(folder, SnowflakeLayout.ConfName, directory: false, SafeAccess.Read);
                return !SnowflakeConf.TryParse(System.Text.Encoding.ASCII.GetString(SafeFs.ReadAll(file, MaxConfBytes)), out _, out _);
            }
            catch (Exception e) when (SafeFs.IsNotThere(e)) { return true; }
        }
        catch (Exception)
        {
            // the folder is not there or closed, or the file is held just now: read every few seconds, so the next look tells
            return false;
        }
    }

    /// <summary>
    /// Null if nothing answers, the page is not the proxy's, or a process other than <paramref name="processId"/> (the service) took the
    /// connection. The page's key goes in the Authorization header, never in the address, and only once the service's process is known to
    /// have taken the connection.
    /// </summary>
    public static Task<SnowflakeReading?> FetchAsync(int port, int processId, CancellationToken cancel = default) => FetchAsync(port, processId, StatusKeyPath, FetchLimit, cancel);

    /// <summary>For the whole fetch, headers and body.</summary>
    internal static readonly TimeSpan FetchLimit = TimeSpan.FromSeconds(4);

    internal static async Task<SnowflakeReading?> FetchAsync(int port, int processId, string keyPath, TimeSpan limit, CancellationToken cancel)
    {
        if (port is < 1024 or > 65535 || processId <= 0) { return null; }
        // the service makes a new key each time it starts
        string? key = await Task.Run(() => ReadStatusKey(keyPath), CancellationToken.None).ConfigureAwait(false);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(limit);   // HttpClient's own timeout ends at the headers; this one covers the body too
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, $"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}/metrics");
            request.Headers.ConnectionClose = true;   // and the connection is not kept for another fetch
            if (key is not null) { request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key); }
            using HttpClient http = ClientFor(processId);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK) { return null; }
            if (response.Content.Headers.ContentLength > MaxPageBytes) { return null; }
            using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using MemoryStream page = new();
            byte[] buffer = new byte[16384];
            int read;
            while ((read = await body.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (page.Length + read > MaxPageBytes) { return null; }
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
    /// Asks Windows which process took the connection before anything is sent. Any but <paramref name="expected"/> is refused, so a program
    /// that listens beside the proxy, or took its port while it was stopped, is never read as the proxy.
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
            // Windows lists the connection as soon as it is made; a short wait covers a slow table
            for (int look = 0; look < 4 && server == 0; look++)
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
    /// Null unless the port belongs to the service (<see cref="ProxyListeners.Problem"/>) and the service's process takes the connection.
    /// </summary>
    public static async Task<SnowflakeReading?> ReadAsync(CancellationToken cancel = default) =>
        await Task.Run(OwnPort, CancellationToken.None).ConfigureAwait(false) is { } own   // file and Windows work off the UI thread
            ? WithStop(await FetchAsync(own.Port, own.ProcessId, cancel).ConfigureAwait(false), StopFound.Read)
            : null;

    /// <summary>Adds what the stop's file says to a reading of stopped sharing. For any other the file is not read.</summary>
    internal static SnowflakeReading? WithStop(SnowflakeReading? reading, Func<StopFound?> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        return reading is { State: ProxyState.PausedByUser } stopped ? stopped with { Stop = read() } : reading;
    }

    private static (int Port, int ProcessId)? OwnPort() =>
        ReadInstalledPort() is { } port && ServicesProcess(port, new WindowsServiceQuery().Status, ProxyListeners.Read) is { } pid ? (port, pid) : null;

    /// <summary>
    /// The service's process when it is what takes connections to the port on 127.0.0.1, else null. Windows not saying counts as no.
    /// </summary>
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
