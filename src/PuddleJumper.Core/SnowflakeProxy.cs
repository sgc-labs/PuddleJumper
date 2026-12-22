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
/// Finds the local Snowflake proxy and asks it how it is. The proxy's settings are in a folder only administrators
/// can change (Puddle Jumper's setup makes it so); this reads them without following a link, takes the metrics port from
/// them, and reads the proxy's page on 127.0.0.1 only. A failure gives no reading instead of an exception.
/// </summary>
public static class SnowflakeProxy
{
    /// <summary>The Windows service's name.</summary>
    public const string ServiceName = "SgcSnowflake";

    /// <summary>The most a speed limit may be set to, in megabits a second.</summary>
    public const int MaxMbit = 10000;

    /// <summary>The name of the speed limit for a service: each service its own, so a test never touches the real one's.</summary>
    public static string SpeedLimitName(string service) => "SgcLabs-" + service;

    /// <summary>
    /// The number an earlier version's Windows speed limit still holds sharing to, in whole megabits a second; 0 when there is none, when the name is another
    /// program's, and on Windows Home, which never applies one (Windows is then not asked for it). Throws what <see cref="WindowsSpeedLimits.IsLookupFailure"/> knows when Windows does not say.
    /// </summary>
    public static int OldSpeedMbit(ISpeedLimits limits, bool home)
    {
        if (home) { return 0; }
        OldSpeedLimit old = new(limits, ServiceName, RootPath, () => false);
        return old.Counts(old.Find());
    }

    /// <summary>The speed limit in force when the program holds one and Windows may still hold an old one: the lower, where 0 is none.</summary>
    public static int SpeedInForce(int programMbit, int oldMbit) => OldSpeedLimit.Lower(programMbit, oldMbit);

    /// <summary>The firewall rule name that keeps a service's program off the home network. Each service has its own, like the speed limit.</summary>
    public static string HomeNetworkBlockName(string service) => "SgcLabs-" + service + "-HomeNetwork";

    /// <summary>
    /// Addresses the sharing program may never send to, in Windows Firewall syntax. LocalSubnet covers this PC's subnets, including
    /// a public IPv6 home subnet only when Windows is told it is on-link; it misses other home subnets and the rest of a network
    /// where Windows got a single address. The list adds 0.0.0.0/8, private IPv4 (RFC 1918), link-local, shared address space
    /// (RFC 6598, used by some VPNs), multicast, broadcast, and IPv6 unique local, site-local, link-local, multicast and
    /// local-use NAT64 (RFC 8215). The people served use public addresses, so none is lost.
    /// </summary>
    public const string HomeNetworkAddresses = "LocalSubnet,0.0.0.0/8,10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,169.254.0.0/16,100.64.0.0/10,224.0.0.0/4,255.255.255.255,fc00::/7,fec0::/10,fe80::/10,ff00::/8,64:ff9b:1::/48";

    /// <summary>The most a settings file or a metrics page may be before it is refused.</summary>
    internal const int MaxConfBytes = 4096, MaxPageBytes = 1 << 20;

    /// <summary>
    /// Makes a client for one fetch. Each fetch gets its own, so a pooled connection is never reused for a fetch that expects a different process.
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
    /// The status page's key: the proxy makes a new one each time it starts and saves it in its data folder, which only administrators,
    /// the system, the service and the account that set sharing up can read. The page answers only a request that carries it.
    /// </summary>
    public static string StatusKeyPath => StatusKeyIn(RootPath);

    /// <summary>Where the proxy whose folder is <paramref name="root"/> (the folder of its snowflake.conf) saves its status page's key.</summary>
    public static string StatusKeyIn(string root) => Path.Combine(root, "data", "status.key");

    /// <summary>A key's length: 32 random bytes written as lower-case hex.</summary>
    internal const int StatusKeyLength = 64;

    /// <summary>
    /// The key in the file at <paramref name="path"/>, or null when it is missing, cannot be read (another account set sharing up),
    /// or is not exactly <see cref="StatusKeyLength"/> lower-case hex characters.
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
    /// The metrics port named in a settings file (1024 to 65535), or null. It is read as strictly as the proxy reads it:
    /// key at the start of a line, plain digits only, and the key given once.
    /// </summary>
    public static int? ReadMetricsPort(string? confText)
    {
        if (string.IsNullOrEmpty(confText) || confText.Length > MaxConfBytes) { return null; }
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
            return ReadMetricsPort(System.Text.Encoding.ASCII.GetString(SafeFs.ReadAll(file, MaxConfBytes)));
        }
        catch (Exception)
        {
            return null;   // whatever goes wrong, the answer is "no port": this is read every few seconds and must never end the app
        }
    }

    /// <summary>
    /// Whether Windows denies this account a read of the installed settings file, as when another Windows account set up sharing.
    /// A missing file or any other failure is not a refusal.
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

    /// <summary>Whether the installed settings file is gone from a folder that is there, or is read and is no settings file. False when it cannot be told.</summary>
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
            return false;   // the folder is not there or closed, or the file is held just now: read every few seconds, so the next look tells
        }
    }

    /// <summary>
    /// Fetches the proxy's reading from 127.0.0.1:<paramref name="port"/>. Returns null if nothing answers, the page is not the proxy's,
    /// or a process other than <paramref name="processId"/> (the service) took the connection: the page is trusted only from that process.
    /// The request carries the page's key (<see cref="StatusKeyPath"/>) in its Authorization header; the key is sent only once the
    /// service's process is known to have taken the connection, and never in the address.
    /// </summary>
    public static Task<SnowflakeReading?> FetchAsync(int port, int processId, CancellationToken cancel = default) => FetchAsync(port, processId, StatusKeyPath, FetchLimit, cancel);

    /// <summary>The longest the whole fetch, headers and body, may take.</summary>
    internal static readonly TimeSpan FetchLimit = TimeSpan.FromSeconds(4);

    internal static async Task<SnowflakeReading?> FetchAsync(int port, int processId, string keyPath, TimeSpan limit, CancellationToken cancel)
    {
        if (port is < 1024 or > 65535 || processId <= 0) { return null; }
        // read for each fetch: the service makes a new key each time it starts. With no key, no header is sent and the page answers nothing.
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
    /// Connects to 127.0.0.1 and asks Windows which process took the connection before sending anything. Any process but
    /// <paramref name="expected"/> is refused, so a program listening beside the proxy, or one that took its port while it
    /// was stopped, is never read as the proxy.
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
    /// Reads the proxy using the installed settings, or returns null. The port must belong to the service (<see cref="ProxyListeners.Problem"/>),
    /// and the connection the page is read over must be taken by the service's process.
    /// </summary>
    public static async Task<SnowflakeReading?> ReadAsync(CancellationToken cancel = default) =>
        await Task.Run(OwnPort, CancellationToken.None).ConfigureAwait(false) is { } own   // file and Windows work off the UI thread
            ? WithStop(await FetchAsync(own.Port, own.ProcessId, cancel).ConfigureAwait(false), StopFound.Read)
            : null;

    /// <summary>A reading of stopped sharing, with what the stop's file says; any other reading as it is, the file not read.</summary>
    internal static SnowflakeReading? WithStop(SnowflakeReading? reading, Func<StopFound?> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        return reading is { State: ProxyState.PausedByUser } stopped ? stopped with { Stop = read() } : reading;
    }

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
