// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;

namespace PjPack;

/// <summary>What the installer's pages should carry: the two pictures' bytes and the welcome and finish text, read from the repository.</summary>
/// <param name="Dialog">The 493 x 312 picture on the first and last pages.</param>
/// <param name="Banner">The 493 x 58 strip at the top of the other pages.</param>
/// <param name="Welcome">The text of the first page.</param>
/// <param name="Conclusion">The text of the last page, above the box that opens the app.</param>
public sealed record InstallerArtFiles(byte[] Dialog, byte[] Banner, string Welcome, string Conclusion)
{
    /// <summary>Reads them from the repository.</summary>
    public static InstallerArtFiles FromRepo(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        return new(
            File.ReadAllBytes(Path.Combine(repoRoot, PackFacts.DialogArtPath)),
            File.ReadAllBytes(Path.Combine(repoRoot, PackFacts.BannerArtPath)),
            File.ReadAllText(Path.Combine(repoRoot, PackFacts.WelcomePath)),
            File.ReadAllText(Path.Combine(repoRoot, PackFacts.ConclusionPath)));
    }
}

/// <summary>
/// Puddle Jumper's look in the MSI's own pages (issue #26): vpk puts the two pictures in the Binary table under WiX's names and the two texts in the
/// Property table. vpk copies the pictures byte for byte, and the text as the file has it, line ends included (CR LF, from .gitattributes; read from a
/// pack made with vpk 1.2.161). The pictures are compared byte for byte and the words with line ends set aside, so a template that renames, drops or
/// changes one fails the release instead of shipping Windows' grey pages.
/// </summary>
public static class InstallerArt
{
    /// <summary>The Binary table's names for the pictures, as WiX's dialogs use them.</summary>
    public const string DialogStream = "WixUI_Bmp_Dialog", BannerStream = "WixUI_Bmp_Banner";

    /// <summary>The properties the first and last pages show.</summary>
    public const string WelcomeProperty = "MsiWelcomeDescription", ConclusionProperty = "WIXUI_EXITDIALOGOPTIONALTEXT";

    /// <summary>The sizes Windows Installer's pages draw the pictures at.</summary>
    public const int Width = 493, DialogHeight = 312, BannerHeight = 58;

    /// <summary>
    /// What may not be in the welcome and finish text: vpk writes it into an XML attribute without escaping (so &lt;, &gt;, &amp; and a double quote break
    /// the pack or the text), and Windows Installer reads [ ] { } in a property shown on a page as its own formatting.
    /// </summary>
    public static readonly char[] Forbidden = ['<', '>', '&', '"', '[', ']', '{', '}'];

    /// <summary>
    /// What may not be in it either: WiX expands $(...) and !(...) in the source vpk writes the text into, so $(env.USERNAME) would put the name of
    /// whoever packs into a public MSI.
    /// </summary>
    public static readonly string[] ForbiddenSequences = ["$(", "!("];

    /// <summary>Why a picture cannot be the installer's, or null: it must be an uncompressed 24-bit BMP of exactly the size its page draws.</summary>
    public static string? PictureProblem(string name, ReadOnlySpan<byte> bmp, int width, int height)
    {
        if (bmp.Length < 54 || bmp[0] != (byte)'B' || bmp[1] != (byte)'M' || BitConverter.ToInt32(bmp[14..18]) < 40) { return $"{name} is not a BMP."; }
        int w = BitConverter.ToInt32(bmp[18..22]), h = BitConverter.ToInt32(bmp[22..26]);
        short bits = BitConverter.ToInt16(bmp[28..30]);
        int compression = BitConverter.ToInt32(bmp[30..34]);
        if (w != width || (h != height && h != -height)) { return $"{name} is {w} x {(h == int.MinValue ? "too many" : Math.Abs(h).ToString(System.Globalization.CultureInfo.InvariantCulture))}, not {width} x {height}: Windows Installer would stretch it."; }
        if (bits != 24 || compression != 0) { return $"{name} is not an uncompressed 24-bit BMP (it has {bits} bits a pixel): Windows Installer shows only that kind."; }
        long pixels = BitConverter.ToUInt32(bmp[10..14]) + (long)((width * 3 + 3) & ~3) * height;   // each row padded to four bytes
        return bmp.Length < pixels ? $"{name} stops after {bmp.Length} bytes, before the end of its picture ({pixels}): it was cut short." : null;
    }

    /// <summary>Why a text cannot be on the installer's page, or null.</summary>
    public static string? TextProblem(string name, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (string.IsNullOrWhiteSpace(text)) { return $"{name} is empty."; }
        int bad = text.IndexOfAny(Forbidden);
        if (bad >= 0) { return $"{name} has '{text[bad]}', which vpk or Windows Installer would read as markup: write it without it."; }
        string? sequence = ForbiddenSequences.FirstOrDefault(q => text.Contains(q, StringComparison.Ordinal));
        return sequence is null ? null : $"{name} has '{sequence}', which WiX would expand when vpk packs it: write it without it.";
    }

    /// <summary>The words with line ends set aside: each CR LF made LF, and the last line ends dropped (vpk keeps the file's own).</summary>
    public static string Words(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');

    /// <summary>Everything about the pages' look that is not as the repository says, each as one sentence; empty when all four are as the repository has them.</summary>
    public static IReadOnlyList<string> Problems(IMsiTables msi, InstallerArtFiles expected)
    {
        ArgumentNullException.ThrowIfNull(msi);
        ArgumentNullException.ThrowIfNull(expected);
        List<string> problems = [];
        foreach ((string stream, byte[] want, string what) in new[] { (DialogStream, expected.Dialog, "the first and last pages' picture"), (BannerStream, expected.Banner, "the other pages' strip") })
        {
            byte[]? got = msi.Binary(stream);
            if (got is null) { problems.Add($"The MSI has no {stream} ({what})."); }
            else if (!got.AsSpan().SequenceEqual(want)) { problems.Add($"The MSI's {stream} is not {what} in the repository (SHA-256 {Hash(got)}, not {Hash(want)}): it shows Windows' default or an old picture."); }
        }
        Dictionary<string, string> property = msi.Rows("Property", "Property", "Value").ToDictionary(r => r[0], r => r[1], StringComparer.Ordinal);
        foreach ((string name, string want, string what) in new[] { (WelcomeProperty, expected.Welcome, "the first page's text"), (ConclusionProperty, expected.Conclusion, "the last page's text") })
        {
            if (!property.TryGetValue(name, out string? got)) { problems.Add($"The MSI has no {name} ({what}): the page shows Windows Installer's own words."); }
            else if (Words(got) != Words(want)) { problems.Add($"The MSI's {name} is not {what} in the repository."); }
        }
        return problems;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes))[..12];
}
