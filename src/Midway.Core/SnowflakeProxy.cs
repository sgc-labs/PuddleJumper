// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Net;
using System.Net.Http;

namespace Midway.Core;

/// <summary>
/// Finds the local Snowflake proxy and asks it how it is. The proxy's settings are in a folder only administrators
/// can change (Midway's setup makes it so); this reads them without following a link, takes the metrics port from
/// them, and reads the proxy's page on 127.0.0.1 only. Every failure is "no reading", never an exception.
/// </summary>
public static class SnowflakeProxy
{
    /// <summary>The Windows service's name.</summary>
    public const string ServiceName = "MidwaySnowflake";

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

    /// <summary>The settings file: %ProgramData%\Midway\Snowflake\snowflake.conf, with ProgramData from Windows' records.</summary>
    public static string ConfPath => Path.Combine(MachineFolders.Get(MachineFolder.ProgramData), "Midway", "Snowflake", "snowflake.conf");

    /// <summary>The metrics port a settings file names (1024 to 65535), or null.</summary>
    public static int? ReadMetricsPort(string? confText)
    {
        if (string.IsNullOrEmpty(confText) || confText.Length > MostConfBytes) { return null; }
        foreach (string raw in confText.Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith("MetricsPort=", StringComparison.Ordinal)) { continue; }
            string value = line["MetricsPort=".Length..];
            return value.Length <= 5 && value.All(char.IsAsciiDigit) && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port is >= 1024 and <= 65535
                ? port : null;
        }
        return null;
    }

    /// <summary>The port in the installed settings file, or null when there is none or it cannot be read safely.</summary>
    public static int? ReadInstalledPort()
    {
        try
        {
            using SafeNode file = SafeFs.OpenRoot(ConfPath, directory: false, SafeAccess.Read);
            return ReadMetricsPort(System.Text.Encoding.ASCII.GetString(SafeFs.ReadAll(file, MostConfBytes)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The proxy's reading from 127.0.0.1:<paramref name="port"/>, or null when nothing answers or the answer is not the host's page.</summary>
    public static async Task<SnowflakeReading?> FetchAsync(int port, CancellationToken cancel = default)
    {
        if (port is < 1024 or > 65535) { return null; }
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, $"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}/metrics");
            using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK) { return null; }
            if (response.Content.Headers.ContentLength > MostPageBytes) { return null; }
            using Stream body = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            using MemoryStream page = new();
            byte[] buffer = new byte[16384];
            int read;
            while ((read = await body.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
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
        ReadInstalledPort() is { } port ? await FetchAsync(port, cancel).ConfigureAwait(false) : null;
}
