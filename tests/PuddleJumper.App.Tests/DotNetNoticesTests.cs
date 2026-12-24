// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Which of .NET's files with native code is under which licence, by Microsoft's own list (https://github.com/dotnet/core/blob/main/license-information-windows.md,
/// read 24 Dec 2026, for .NET 11.0.1): it names those under other terms, and says that every other file is under MIT. The runtime packs say MIT for all, so they
/// cannot be asked. No test sees Microsoft change its list: it is read again when .NET's first number changes.
/// </summary>
internal static partial class DotNetFiles
{
    public const string LibraryLicence = "[.NET Library License](https://dotnet.microsoft.com/dotnet_library_license.htm)";
    public const string WindowsSdkLicence = "[Windows SDK License](https://learn.microsoft.com/legal/windows-sdk/license)";

    /// <summary>The files Puddle Jumper ships that Microsoft names, each with its licence there.</summary>
    public static IReadOnlyDictionary<string, string> NotMit { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["coreclr.dll"] = LibraryLicence,
        ["Microsoft.DiaSymReader.Native.amd64.dll"] = LibraryLicence,
        ["PresentationNative_cor3.dll"] = LibraryLicence,
        ["vcruntime140_cor3.dll"] = LibraryLicence,
        ["wpfgfx_cor3.dll"] = LibraryLicence,
        ["D3DCompiler_47_cor3.dll"] = WindowsSdkLicence,
    };

    /// <summary>The files with native code that Puddle Jumper ships and Microsoft does not name: MIT, by its list. The last line's are part .NET code.</summary>
    private static readonly HashSet<string> Mit = new(StringComparer.OrdinalIgnoreCase)
    {
        "clretwrc.dll", "clrgc.dll", "clrgcexp.dll", "clrjit.dll", "hostfxr.dll", "hostpolicy.dll", "ijwhost.dll", "mscordaccore.dll", "mscordbi.dll", "msquic.dll",
        "PenImc_cor3.dll", "System.IO.Compression.Native.dll",
        "DirectWriteForwarder.dll", "System.Printing.dll",
    };

    /// <summary>True when somebody has looked this file up.</summary>
    public static bool IsKnown(string name) => NotMit.ContainsKey(name) || Mit.Contains(name) || VersionedDebugFile().IsMatch(name);

    /// <summary>mscordaccore.dll a second time, under a name with .NET's version in it.</summary>
    [GeneratedRegex(@"^mscordaccore_amd64_amd64_[0-9.]+\.dll$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex VersionedDebugFile();
}

/// <summary>
/// THIRD-PARTY-NOTICES.md says which of .NET's files are not under MIT. That those are the files a release holds, and that a new one is looked up first, is
/// checked on a real publish (PublishLayoutTests.EachNativeFileOfDotNetHasItsLicenceLookedUp).
/// </summary>
public sealed class DotNetNoticesTests
{
    private static string Section()
    {
        string text = File.ReadAllText(Repo.File("THIRD-PARTY-NOTICES.md")).ReplaceLineEndings("\n");
        int start = text.IndexOf("\n### .NET runtime and WPF\n", StringComparison.Ordinal), end = text.IndexOf("\n<pre>\n", start + 1, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "THIRD-PARTY-NOTICES.md has no section \".NET runtime and WPF\"");
        return text[start..end];
    }

    [Fact]
    public void TheNoticesNameEachFileThatIsNotUnderMitByItsOwnLicence()
    {
        // every entry "under the [licence](address): `file`, `file`", so a file under a licence that is new here is wanted too
        string[] named = [.. Regex.Split(Section(), @"\n\s*- ").Select(e => Regex.Match(e, @"^under the (\[[^\]]+\]\([^)]+\)):")).Where(m => m.Success)
            .SelectMany(m => Regex.Matches(m.Result("$'"), "`([^`]+)`").Select(f => f.Groups[1].Value + ": " + m.Groups[1].Value)).Order(StringComparer.Ordinal)];
        Assert.Equal(DotNetFiles.NotMit.Select(f => f.Key + ": " + f.Value).Order(StringComparer.Ordinal), named);
    }

    [Fact]
    public void ThePermissionIsTheFoundationsTextForTheLicencesTheNoticesName()
    {
        string text = Regex.Replace(File.ReadAllText(Repo.File("LICENSE-EXCEPTION.md")), @"[\s>]+", " ");
        Assert.Contains("Additional permission under GNU GPL version 3 section 7 If you modify this Program, or any covered work, by linking or combining it with the .NET runtime"
            + " and Windows Presentation Foundation (or modified versions of them), containing parts covered by the terms of the .NET Library License or the Windows SDK License,"
            + " the licensors of this Program grant you additional permission to convey the resulting work. ", text, StringComparison.Ordinal);
        Assert.All(DotNetFiles.NotMit.Values.Distinct(), licence => Assert.Contains(licence, text, StringComparison.Ordinal));
        Assert.Contains("[LICENSE-EXCEPTION.md](LICENSE-EXCEPTION.md)", Section(), StringComparison.Ordinal);
    }

    [Fact]
    public void NothingSaysThatAllOfDotNetIsUnderMit()
    {
        Assert.Contains("- **Licence:** MIT, below, for all but these, which\n  [Microsoft lists](https://github.com/dotnet/core/blob/main/license-information-windows.md):\n", Section(), StringComparison.Ordinal);
        string row = Assert.Single(File.ReadAllLines(Repo.File("THIRD-PARTY-NOTICES.md")), l => l.StartsWith("| [.NET runtime and WPF]", StringComparison.Ordinal));
        Assert.Contains("| MIT, .NET Library License, Windows SDK License |", row, StringComparison.Ordinal);
    }
}
