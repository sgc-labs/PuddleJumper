// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Net;
using System.Net.Http;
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

    /// <summary>The most a settings file or a metrics page may be before it is refused.</summary>
    internal const int MostConfBytes = 4096, MostPageBytes = 1 << 20;

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        UseProxy = false,                 // the page is on this PC: never through a proxy server
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(2),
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

    /// <summary>The proxy's reading from 127.0.0.1:<paramref name="port"/>, or null when nothing answers or the answer is not the host's page.</summary>
    public static Task<SnowflakeReading?> FetchAsync(int port, CancellationToken cancel = default) => FetchAsync(port, FetchLimit, cancel);

    /// <summary>The longest the whole fetch, headers and body, may take.</summary>
    internal static readonly TimeSpan FetchLimit = TimeSpan.FromSeconds(4);

    internal static async Task<SnowflakeReading?> FetchAsync(int port, TimeSpan limit, CancellationToken cancel)
    {
        if (port is < 1024 or > 65535) { return null; }
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(limit);   // HttpClient's own timeout ends at the headers; this one covers the body too
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, $"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}/metrics");
            using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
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

    /// <summary>The proxy's reading using the installed settings, or null.</summary>
    public static async Task<SnowflakeReading?> ReadAsync(CancellationToken cancel = default) =>
        await Task.Run(ReadInstalledPort, CancellationToken.None).ConfigureAwait(false) is { } port   // file work off the UI thread
            ? await FetchAsync(port, cancel).ConfigureAwait(false)
            : null;
}
