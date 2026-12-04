// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace GeoIpExtract;

/// <summary>
/// <code>
/// dotnet run -c Release --project tools\GeoIpExtract -- &lt;full path of tor-expert-bundle-windows-x86_64-&lt;version&gt;.tar.gz&gt; --verify [--key &lt;file&gt;] [--out &lt;folder&gt;] [--allow-older]
/// dotnet run -c Release --project tools\GeoIpExtract -- &lt;full path of the bundle&gt; --sha256 &lt;64 hex digits&gt; [--out &lt;folder&gt;] [--allow-older]
/// </code>
/// <para>
/// Takes the two country lists out of a Tor Expert Bundle and writes assets\geoip: geoip, geoip6, SHA256SUMS and NOTICE.txt.
/// With <c>--verify</c> (issue #185) it first checks the bundle itself, offline, from the three small files downloaded beside it
/// (<c>&lt;bundle&gt;.asc</c>, <c>sha256sums-signed-build.txt</c> and <c>sha256sums-signed-build.txt.asc</c>): both signatures are by the Tor
/// Browser Developers key (pinned by fingerprint; <c>--key</c> names a copy fetched live, else Chappa'ai's own copy in tools\ is used), the
/// signed list names exactly this file with this hash, the release is under 90 days old and not older than the one already in the folder
/// (<see cref="TorBundleVerifier"/>). With <c>--sha256</c> it takes the hash from someone who verified the bundle by other means.
/// Either way it refuses, and writes nothing, when the file is not the one checked or the lists or their headers are not what is
/// expected (docs\geoip-lists.md). Exit code: 0 done, 2 refused (nothing written), 1 the command line was wrong. It downloads nothing.
/// </para>
/// </summary>
public static class Program
{
    /// <summary>The program's entry.</summary>
    public static int Main(string[] args) => Run(args, Console.Out, Console.Error, DateTimeOffset.UtcNow, DefaultRepositoryFolder());

    /// <summary>The whole command, with its output and clock given (a test passes its own).</summary>
    /// <param name="args">The command line.</param>
    /// <param name="output">Where the result goes.</param>
    /// <param name="error">Where a wrong command line is told.</param>
    /// <param name="now">The current time, for the signatures' age.</param>
    /// <param name="repository">The folder holding the solution (*.sln; for the default output folder and key copy), or null when not in a checkout.</param>
    /// <param name="pinnedFingerprint">The key fingerprint to accept (only a test changes it).</param>
    public static int Run(string[] args, TextWriter output, TextWriter error, DateTimeOffset now, string? repository, string pinnedFingerprint = TorBundleVerifier.PinnedFingerprint)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        string? bundle = null, sha = null, outFolder = null, key = null;
        bool allowOlder = false, verify = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--sha256" when i + 1 < args.Length: sha = args[++i]; break;
                case "--out" when i + 1 < args.Length: outFolder = args[++i]; break;
                case "--key" when i + 1 < args.Length: key = args[++i]; break;
                case "--verify": verify = true; break;
                case "--allow-older": allowOlder = true; break;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal) || bundle is not null) { return Usage(error, $"Not understood: {args[i]}"); }
                    bundle = args[i];
                    break;
            }
        }
        if (bundle is null) { return Usage(error, "The bundle is needed."); }
        if (verify == (sha is not null)) { return Usage(error, "Give exactly one of --verify (check the bundle's signatures here) and --sha256 (its hash from a list you verified yourself)."); }
        if (key is not null && !verify) { return Usage(error, "--key is only used with --verify."); }
        outFolder ??= repository is null ? null : Path.Combine(repository, "assets", "geoip");
        if (outFolder is null) { return Usage(error, "assets\\geoip was not found above the current folder: give --out."); }
        bundle = Path.GetFullPath(bundle);
        outFolder = Path.GetFullPath(outFolder);

        if (verify)
        {
            key ??= repository is null ? null : KeyCopy(repository);
            if (key is null) { return Usage(error, "The copy of the key (tools\\tor-browser-developers.asc, here or in the shared library's tools folder) was not found above the current folder: give --key."); }
            string beside = Path.GetDirectoryName(bundle) ?? string.Empty;
            VerifyOutcome verified = TorBundleVerifier.Verify(
                bundle,
                bundle + ".asc",
                Path.Combine(beside, TorBundleVerifier.SumsName),
                Path.Combine(beside, TorBundleVerifier.SumsName + ".asc"),
                Path.GetFullPath(key),
                allowOlder ? null : outFolder,
                now,
                pinnedFingerprint);
            output.WriteLine(verified.Message);
            if (!verified.Ok) { return 2; }
            sha = verified.Sha256;
        }

        ExtractOutcome outcome = Extractor.Run(bundle, sha!, outFolder, allowOlder);
        output.WriteLine(outcome.Message);
        if (!outcome.Done) { return 2; }
        output.WriteLine();
        output.WriteLine("Now, in the same commit (GeoIpShippingTests fails without them):");
        output.WriteLine("  1. add assets\\geoip\\geoip, geoip6, SHA256SUMS and NOTICE.txt;");
        output.WriteLine("  2. add the notice to THIRD-PARTY-NOTICES.md (the section and table row are in docs\\geoip-lists.md), with this line as it is:");
        output.WriteLine();
        output.WriteLine(outcome.Entry);
        return 0;
    }

    private static int Usage(TextWriter error, string problem)
    {
        error.WriteLine(problem);
        error.WriteLine("GeoIpExtract <full path of tor-expert-bundle-windows-x86_64-<version>.tar.gz> --verify [--key <file>] [--out <folder>] [--allow-older]");
        error.WriteLine("  (with the bundle's .asc, sha256sums-signed-build.txt and sha256sums-signed-build.txt.asc in the same folder)");
        error.WriteLine("GeoIpExtract <full path of the bundle> --sha256 <64 hex digits> [--out <folder>] [--allow-older]");
        return 1;
    }

    /// <summary>The copy of the Tor Browser Developers key in the checkout: its own tools folder (the one repository that holds everything), else the shared library's (lib\sgc-shared, which holds it).</summary>
    private static string? KeyCopy(string repository)
    {
        string own = Path.Combine(repository, "tools", "tor-browser-developers.asc");
        string library = Path.Combine(repository, "lib", "sgc-shared", "tools", "tor-browser-developers.asc");
        return File.Exists(own) || !File.Exists(library) ? own : library;
    }

    /// <summary>The folder with the solution (*.sln) that the current folder is in, or null.</summary>
    private static string? DefaultRepositoryFolder()
    {
        for (DirectoryInfo? d = new(Directory.GetCurrentDirectory()); d is not null; d = d.Parent)
        {
            if (d.EnumerateFiles("*.sln").Any()) { return d.FullName; }
        }
        return null;
    }
}
