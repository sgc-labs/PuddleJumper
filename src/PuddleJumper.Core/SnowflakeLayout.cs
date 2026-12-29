// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// Where a Snowflake proxy lives on disk, and how Puddle Jumper knows its own. A removal touches only a folder whose marker says it is this
/// service's proxy, and setup uses only a program with the pinned SHA-256.
/// </summary>
public static partial class SnowflakeLayout
{
    public const string ExeName = "sgc-snowflake.exe", ConfName = "snowflake.conf", MarkerName = "sgc-setup.txt";

    /// <summary>
    /// For an update: the new program as it is put in place, and the old one until the new one answers. Both are in the proxy's folder, so
    /// a rename stays on one volume. Neither is run.
    /// </summary>
    public const string NewExeName = "sgc-snowflake.exe.new", OldExeName = "sgc-snowflake.exe.old";

    /// <summary>
    /// The marker's line that says Puddle Jumper set the proxy up. Chappa'ai's script writes <c>app=Chappaai</c>; older markers of either
    /// app have no such line, so their owner cannot be told.
    /// </summary>
    public const string SetUpByPuddleJumperLine = "app=PuddleJumper";

    public const int MaxMarkerBytes = 4096;

    /// <summary>The one command line a Snowflake proxy service has.</summary>
    public static string ImagePath(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        return "\"" + Path.Join(root, ExeName) + "\" -config \"" + Path.Join(root, ConfName) + "\"";
    }

    /// <summary>The hash is the one "at set-up": an update does not rewrite the marker.</summary>
    public static string Marker(string service, DateTime setUpUtc, string hostSha256)
    {
        RequireService(service);
        RequireSha(hostSha256);
        return $"service={service}\r\nkind=snowflake\r\n{SetUpByPuddleJumperLine}\r\nset up={setUpUtc.ToUniversalTime():yyyy-MM-dd HH:mm} UTC by Puddle Jumper\r\nhost-sha256-at-setup={hostSha256}\r\n";
    }

    /// <summary>True when the marker names exactly this service and says it is a Snowflake proxy's folder.</summary>
    public static bool MarkerIsFor(string? text, string service)
    {
        RequireService(service);
        if (text is null || text.Length > MaxMarkerBytes) { return false; }
        string[] lines = Lines(text);
        return lines.Contains("service=" + service, StringComparer.Ordinal) && lines.Contains("kind=snowflake", StringComparer.Ordinal);
    }

    /// <summary>A marker with two <c>app=</c> lines proves nothing.</summary>
    public static bool MarkerProvesPuddleJumper(string? text, string service) =>
        MarkerIsFor(text, service) && Lines(text!).Where(l => l.StartsWith("app=", StringComparison.OrdinalIgnoreCase)).ToArray() is [SetUpByPuddleJumperLine];

    /// <summary>Both apps' older markers name none. Only then may the service's own record say whose it is.</summary>
    public static bool MarkerNamesNoApp(string? text, string service) =>
        MarkerIsFor(text, service) && !Lines(text!).Any(l => l.StartsWith("app=", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The marker says so, or it names no app and the service carries Puddle Jumper's record. Never when that record names another app.
    /// </summary>
    public static bool IsPuddleJumpers(string? marker, string service, IServiceRecords? records) =>
        records?.NamesAnother(service) != true
        && (MarkerProvesPuddleJumper(marker, service) || (MarkerNamesNoApp(marker, service) && records?.ProvesPuddleJumper(service) == true));

    private static string[] Lines(string text) => text.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();

    /// <summary>As 64 lowercase hex digits.</summary>
    public static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static bool IsPinned(ReadOnlySpan<byte> bytes, string pinnedSha256)
    {
        RequireSha(pinnedSha256);
        return string.Equals(Sha256(bytes), pinnedSha256, StringComparison.Ordinal);
    }

    private static void RequireService(string service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (!ServiceName().IsMatch(service)) { throw new ArgumentException($"Not a service name: '{service}'.", nameof(service)); }
    }

    private static void RequireSha(string sha)
    {
        ArgumentNullException.ThrowIfNull(sha);
        if (!Sha().IsMatch(sha)) { throw new ArgumentException("A SHA-256 is 64 lowercase hex digits.", nameof(sha)); }
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceName();

    [GeneratedRegex("^[0-9a-f]{64}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sha();
}