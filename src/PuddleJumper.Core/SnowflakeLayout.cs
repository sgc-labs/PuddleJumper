// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// Where a Snowflake proxy lives on disk and how Puddle Jumper recognises its own install.
/// Removal only touches a folder whose marker says it is this service's proxy, and setup only uses an exe with the pinned SHA-256.
/// </summary>
public static partial class SnowflakeLayout
{
    /// <summary>The proxy's program, and the settings file beside it.</summary>
    public const string ExeName = "sgc-snowflake.exe", ConfName = "snowflake.conf", MarkerName = "sgc-setup.txt";

    /// <summary>
    /// Names used while the exe is replaced in an update: the new one as it is put in place, the old one kept until the new one answers.
    /// Both sit in the proxy's folder, so a rename stays on one volume. Neither is run.
    /// </summary>
    public const string NewExeName = "sgc-snowflake.exe.new", OldExeName = "sgc-snowflake.exe.old";

    /// <summary>
    /// Marker line saying Puddle Jumper set the proxy up. Chappa'ai's script writes <c>app=Chappaai</c>;
    /// older markers from either app have no such line, so their owner cannot be told.
    /// </summary>
    public const string SetUpByPuddleJumperLine = "app=PuddleJumper";

    /// <summary>The most bytes a marker may have.</summary>
    public const int MaxMarkerBytes = 4096;

    /// <summary>The one command line a Snowflake proxy service has: its exe and its conf, both in its folder.</summary>
    public static string ImagePath(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        return "\"" + Path.Combine(root, ExeName) + "\" -config \"" + Path.Combine(root, ConfName) + "\"";
    }

    /// <summary>
    /// The marker text setup writes: service, kind, app, time, and the program's hash at set-up.
    /// An update does not rewrite it, hence "at set-up".
    /// </summary>
    public static string Marker(string service, DateTime setUpUtc, string hostSha256)
    {
        RequireService(service);
        RequireSha(hostSha256);
        return $"service={service}\r\nkind=snowflake\r\n{SetUpByPuddleJumperLine}\r\nset up={setUpUtc.ToUniversalTime():yyyy-MM-dd HH:mm} UTC by Puddle Jumper\r\nhost-sha256-at-setup={hostSha256}\r\n";
    }

    /// <summary>True when marker text names exactly this service and says it is a Snowflake proxy's folder (and is not over 4 KB).</summary>
    public static bool MarkerIsFor(string? text, string service)
    {
        RequireService(service);
        if (text is null || text.Length > MaxMarkerBytes) { return false; }
        string[] lines = Lines(text);
        return lines.Contains("service=" + service, StringComparer.Ordinal) && lines.Contains("kind=snowflake", StringComparer.Ordinal);
    }

    /// <summary>
    /// True when the marker is this service's and has exactly one <c>app=</c> line, which is <see cref="SetUpByPuddleJumperLine"/>.
    /// A marker with no app line, another app, or two app lines proves nothing.
    /// </summary>
    public static bool MarkerProvesPuddleJumper(string? text, string service) =>
        MarkerIsFor(text, service) && Lines(text!).Where(l => l.StartsWith("app=", StringComparison.OrdinalIgnoreCase)).ToArray() is [SetUpByPuddleJumperLine];

    /// <summary>
    /// True when the marker is this service's and names no app at all, as both apps' older ones do. Only then may the service's own record say whose it is;
    /// a marker that names another app is never outvoted by it.
    /// </summary>
    public static bool MarkerNamesNoApp(string? text, string service) =>
        MarkerIsFor(text, service) && !Lines(text!).Any(l => l.StartsWith("app=", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// True when the sharing is provably Puddle Jumper's: the marker says so, or it names no app and the service carries Puddle Jumper's record.
    /// Never when that record names another app.
    /// </summary>
    public static bool IsPuddleJumpers(string? marker, string service, IServiceRecords? records) =>
        records?.NamesAnother(service) != true
        && (MarkerProvesPuddleJumper(marker, service) || (MarkerNamesNoApp(marker, service) && records?.ProvesPuddleJumper(service) == true));

    private static string[] Lines(string text) => text.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();

    /// <summary>The SHA-256 of bytes, as 64 lowercase hex digits.</summary>
    public static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>True when the bytes hash to the pinned SHA-256 (compared as exact lowercase text).</summary>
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