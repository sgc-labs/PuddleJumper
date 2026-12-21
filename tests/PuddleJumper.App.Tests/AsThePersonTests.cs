// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Xunit;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A copy of the app that carries on with administrator rights opens web pages, Settings pages and files through <see cref="AsThePerson"/>,
/// so what it opens runs as the signed-in person (docs/for-it-departments.md). A shell start made directly would pass the rights on.
/// </summary>
public sealed class AsThePersonTests
{
    [Fact]
    public void NoWindowOpensAnAddressOrFileWithAShellStartOfItsOwn()
    {
        string source = Path.Combine(Repo.Root, "src", "PuddleJumper.App");
        List<string> direct = [];
        foreach (string file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Contains("Process.Start(", StringComparison.Ordinal) && line.Contains("UseShellExecute = true", StringComparison.Ordinal))
                {
                    direct.Add(Path.GetRelativePath(Repo.Root, file) + ":" + (i + 1));
                }
            }
        }
        Assert.Empty(direct);
    }
}
