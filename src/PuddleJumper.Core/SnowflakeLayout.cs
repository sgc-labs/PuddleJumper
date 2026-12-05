// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// How a Snowflake proxy is laid out on disk and how Chappa'ai recognises its own (port of Get-SnowflakeImagePath, the sgc-setup.txt marker
/// and Read-PinnedExe's hash check from tools\ChappaaiSnowflake.ps1 and Snowflake-Setup.ps1). Removal acts only on a folder whose marker says
/// it is this service's Snowflake proxy, and setup uses only an exe whose SHA-256 is the pinned one.
/// </summary>
public static partial class SnowflakeLayout
{
    /// <summary>The proxy's program, and the settings file beside it.</summary>
    public const string ExeName = "sgc-snowflake.exe", ConfName = "snowflake.conf", MarkerName = "sgc-setup.txt";

    /// <summary>
    /// The names the program has beside itself while it is being replaced (an update): the new one as it is put in place, and the old one kept until the new one answers.
    /// Both are in the proxy's folder (the same volume, so a rename is one step), and neither is ever run.
    /// </summary>
    public const string NewExeName = "sgc-snowflake.exe.new", OldExeName = "sgc-snowflake.exe.old";

    /// <summary>
    /// The marker's line that says Puddle Jumper set the proxy up (issue sgc-labs/Chappaai#229). Chappa'ai's script writes <c>app=Chappaai</c> (<c>app=Midway</c> before the rename of sgc-labs/Chappaai#318), and a marker written by either before
    /// this line was has no such line, so it cannot be told whose it is.
    /// </summary>
    public const string SetUpByPuddleJumperLine = "app=PuddleJumper";

    /// <summary>The most bytes a marker may have.</summary>
    public const int MostMarkerBytes = 4096;

    /// <summary>The one command line a Snowflake proxy service has: its exe and its conf, both in its folder.</summary>
    public static string ImagePath(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        return "\"" + Path.Combine(root, ExeName) + "\" -config \"" + Path.Combine(root, ConfName) + "\"";
    }

    /// <summary>The marker setup writes in the folder: which service it belongs to, that it is a Snowflake proxy, that Puddle Jumper set it up, when, and the hash of the program put there at set-up (an update of the program does not rewrite it, so the line says "at set-up").</summary>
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
        if (text is null || text.Length > MostMarkerBytes) { return false; }
        string[] lines = Lines(text);
        return lines.Contains("service=" + service, StringComparer.Ordinal) && lines.Contains("kind=snowflake", StringComparer.Ordinal);
    }

    /// <summary>
    /// True when marker text is this service's (<see cref="MarkerIsFor"/>) and proves Puddle Jumper set the proxy up: it has exactly one line that names an app,
    /// and that line is <see cref="SetUpByPuddleJumperLine"/>. A marker that names no app (one written before the line was, by either app), another app or
    /// two proves nothing, so the answer is false.
    /// </summary>
    public static bool MarkerProvesPuddleJumper(string? text, string service) =>
        MarkerIsFor(text, service) && Lines(text!).Where(l => l.StartsWith("app=", StringComparison.OrdinalIgnoreCase)).ToArray() is [SetUpByPuddleJumperLine];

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