// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Security;

namespace PuddleJumper.Core;

/// <summary>
/// What the app (never elevated) shows about the proxy's country lists: looks at the start of each list in the proxy's folder, asks the
/// source whether a newer pair can be had, and makes a <see cref="GeoIpReport"/>. A build that carries no pair, a PC whose files cannot
/// be read, or a folder the app is not installed in (a development build, where others can change the files) are not errors: they
/// mean "no pair can be had", so country counts are off and there is no button.
/// </summary>
public static class GeoIpCheck
{
    /// <summary>
    /// Returns the report for this proxy, or null when its settings or lists could not be read. The app then says it could not check.
    /// </summary>
    public static async Task<GeoIpReport?> ReadAsync(SnowflakeSettings? settings, IProxyLists lists, IGeoIpSource source, string root, DateTime nowUtc, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(lists);
        ArgumentNullException.ThrowIfNull(source);
        if (settings is null) { return null; }
        GeoIpFiles? available = null;
        try
        {
            available = await source.FetchAsync(cancel).ConfigureAwait(false);
            if (available is not null && GeoIpLists.Problem(available) is not null) { available = null; }
        }
        catch (Exception e) when (IsFileTrouble(e))
        {
            available = null;   // nothing can be had from here: no button, and not a problem to report
        }
        try
        {
            return GeoIpReport.Read(lists, root, settings, available, nowUtc);
        }
        catch (Exception e) when (IsFileTrouble(e))
        {
            return null;
        }
    }

    /// <summary>Builds the report for the proxy installed on this PC, using the same source as the helper in <paramref name="appFolder"/>.</summary>
    public static Task<GeoIpReport?> ForThisPcAsync(SnowflakeSettings? settings, string appFolder, CancellationToken cancel) =>
        ReadAsync(settings, new ProxyLists(), SnowflakeOperations.GeoIpSource(appFolder, new WindowsPcInventory()), SnowflakeProxy.RootPath, DateTime.UtcNow, cancel);

    private static bool IsFileTrouble(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException or ArgumentException or Win32Exception or NotSupportedException;
}
