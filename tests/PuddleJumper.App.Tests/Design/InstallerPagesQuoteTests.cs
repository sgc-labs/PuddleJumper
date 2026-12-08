// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// docs\design\puddle-jumper-design.md, section 11.8, quotes the installer's text pages word for word (#120): a page edited without the document, or the
/// document without the page, shows here, so the design never quotes words the package does not carry.
/// </summary>
public sealed class InstallerPagesQuoteTests
{
    [Theory]
    [InlineData("InstallerWelcome.txt")]
    [InlineData("InstallerReadme.txt")]
    [InlineData("InstallerConclusion.txt")]
    public void TheDesignDocumentQuotesEachPageAsThePackageCarriesIt(string page)
    {
        string[] doc = File.ReadAllLines(Repo.File("docs/design/puddle-jumper-design.md"));
        int named = Array.FindIndex(doc, l => l.Contains($"(`tools/PjPack/{page}`)", StringComparison.Ordinal));
        Assert.True(named > 0, $"section 11.8 does not quote {page}");
        string[] quoted = [.. doc.Skip(named + 1).SkipWhile(l => l.Length == 0).TakeWhile(l => l.StartsWith('>')).Select(l => l.TrimStart('>').Trim())];
        string[] carried = [.. File.ReadAllLines(Repo.File("tools/PjPack/" + page)).Select(l => l.Trim()).Reverse().SkipWhile(l => l.Length == 0).Reverse()];
        Assert.Equal(carried, quoted);
    }
}
