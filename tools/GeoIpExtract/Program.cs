// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace GeoIpExtract;

/// <summary>
/// dotnet run -c Release --project tools\GeoIpExtract -- &lt;full path of tor-expert-bundle-windows-x86_64-&lt;version&gt;.tar.gz&gt; --sha256 &lt;64 hex digits&gt; [--out &lt;folder&gt;] [--allow-older]
/// <para>
/// Takes the two country lists out of a Tor Expert Bundle that was downloaded and verified (its signature and its release's signed checksum
/// list) by someone else, and writes assets\geoip: geoip, geoip6, SHA256SUMS and NOTICE.txt. --sha256 is the bundle's hash from the
/// signed checksum list: the tool refuses a file that is not exactly that. It refuses, and writes nothing, when the lists or their
/// headers are not what is expected (docs\geoip-lists.md). Exit code: 0 done, 2 refused (nothing written), 1 the command line was wrong.
/// It downloads nothing.
/// </para>
/// </summary>
public static class Program
{
    /// <summary>The program's entry.</summary>
    public static int Main(string[] args)
    {
        string? bundle = null, sha = null, output = null;
        bool allowOlder = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--sha256" when i + 1 < args.Length: sha = args[++i]; break;
                case "--out" when i + 1 < args.Length: output = args[++i]; break;
                case "--allow-older": allowOlder = true; break;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal) || bundle is not null) { return Usage($"Not understood: {args[i]}"); }
                    bundle = args[i];
                    break;
            }
        }
        if (bundle is null || sha is null) { return Usage("The bundle and its SHA-256 are both needed."); }
        output ??= DefaultFolder();
        if (output is null) { return Usage("assets\\geoip was not found above the current folder: give --out."); }
        bundle = Path.GetFullPath(bundle);
        output = Path.GetFullPath(output);
        ExtractOutcome outcome = Extractor.Run(bundle, sha, output, allowOlder);
        Console.WriteLine(outcome.Message);
        if (!outcome.Done) { return 2; }
        Console.WriteLine();
        Console.WriteLine("Now, in the same commit (GeoIpShippingTests fails without them):");
        Console.WriteLine("  1. add assets\\geoip\\geoip, geoip6, SHA256SUMS and NOTICE.txt;");
        Console.WriteLine("  2. add the notice to THIRD-PARTY-NOTICES.md (the section and table row are in docs\\geoip-lists.md), with this line as it is:");
        Console.WriteLine();
        Console.WriteLine(outcome.Entry);
        return 0;
    }

    private static int Usage(string problem)
    {
        Console.Error.WriteLine(problem);
        Console.Error.WriteLine("GeoIpExtract <full path of the verified tor-expert-bundle-windows-x86_64-<version>.tar.gz> --sha256 <64 hex digits> [--out <folder>] [--allow-older]");
        return 1;
    }

    /// <summary>assets\geoip of the checkout the current folder is in (the folder with Midway.sln), or null.</summary>
    private static string? DefaultFolder()
    {
        for (DirectoryInfo? d = new(Directory.GetCurrentDirectory()); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Midway.sln"))) { return Path.Combine(d.FullName, "assets", "geoip"); }
        }
        return null;
    }
}
