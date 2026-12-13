// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Every space in Puddle Jumper's own windows is on the family's 4 px grid (DESIGN_SYSTEM.md section 4), as the shared library's GridAndScaleTests hold the library's
/// look to it. A control's own inner geometry is not spacing; each such value is named here with its reason, and the test fails on any other value off the grid.
/// </summary>
public sealed partial class PjGridTests
{
    /// <summary>Inner geometry, by "element#name.Property=value" (the name left out where the element has none), and why it is not on the grid.</summary>
    private static readonly Dictionary<string, string> Geometry = new(StringComparer.Ordinal)
    {
        ["StateMark#AMark.Margin=0,3,8,0"] = "Settings' state mark: 3 px down, so the 18 px diamond or ring sits on the middle of the first line of the sentence beside it",
    };

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly string[] Properties = ["Margin", "Padding", "Gap"];

    private static IEnumerable<string> Files(string pattern) => Directory.EnumerateFiles(Repo.Src("PuddleJumper.App"), pattern, SearchOption.AllDirectories)
        .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    /// <summary>Each literal spacing value in a XAML file, as "element#name.Property=value" (a setter is named by its target).</summary>
    private static IEnumerable<string> Spacings(XDocument document)
    {
        foreach (XElement e in document.Descendants())
        {
            if (e.Name.LocalName == "Setter")
            {
                string property = (string?)e.Attribute("Property") ?? "";
                string value = (string?)e.Attribute("Value") ?? "";
                if (Properties.Contains(property) && !value.StartsWith('{'))
                {
                    string target = (string?)e.Attribute("TargetName") is { } t ? "#" + t : "";
                    yield return $"Setter{target}.{property}={value}";
                }

                continue;
            }

            foreach (XAttribute a in e.Attributes().Where(a => Properties.Contains(a.Name.LocalName) && !a.Value.StartsWith('{')))
            {
                string name = (string?)e.Attribute(X + "Name") is { } n ? "#" + n : "";
                yield return $"{e.Name.LocalName}{name}.{a.Name.LocalName}={a.Value}";
            }
        }
    }

    private static bool OnGrid(string value) => value.Split(',').All(part => double.TryParse(part.Trim(), CultureInfo.InvariantCulture, out double v) && v % 4 == 0);

    [GeneratedRegex(@"new Thickness\((?<v>[^)]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex ThicknessInCode();

    /// <summary>The space above a line made in code by the family's DialogLook.Line, written with its name (top: 8), as the last argument, or as the last part of a choice (i == 0 ? 0 : 8).</summary>
    [GeneratedRegex(@"DialogLook\.Line\([^;]*?[,:]\s*(?<v>-?[0-9.]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex LineInCode();

    [Fact]
    public void EverySpaceInPuddleJumpersWindowsIsOnTheFourPixelGridOrIsAControlsOwnGeometryWithAReason()
    {
        List<string> off = [];
        HashSet<string> seen = [];
        foreach (string file in Files("*.xaml"))
        {
            foreach (string spacing in Spacings(XDocument.Load(file)))
            {
                if (Geometry.ContainsKey(spacing)) { _ = seen.Add(spacing); continue; }
                if (!OnGrid(spacing[(spacing.IndexOf('=', StringComparison.Ordinal) + 1)..])) { off.Add($"{Path.GetFileName(file)}: {spacing}"); }
            }
        }

        foreach (string file in Files("*.cs"))
        {
            foreach (Match m in ThicknessInCode().Matches(File.ReadAllText(file)))
            {
                if (Geometry.ContainsKey(m.Value)) { _ = seen.Add(m.Value); continue; }
                if (!OnGrid(m.Groups["v"].Value)) { off.Add($"{Path.GetFileName(file)}: {m.Value}"); }
            }

            foreach (Match m in LineInCode().Matches(File.ReadAllText(file)))
            {
                if (!OnGrid(m.Groups["v"].Value)) { off.Add($"{Path.GetFileName(file)}: {m.Value}"); }
            }
        }

        Assert.True(off.Count == 0, "off the 4 px grid: " + string.Join("; ", off));
        Assert.Equal(Geometry.Keys.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));   // every reason still has its place: none is left over
    }

    [Fact]
    public void TheScanFindsSpacingHoweverItIsWritten()
    {
        XDocument d = XDocument.Parse("""
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <Border x:Name="A" Margin="0,6" Padding="{StaticResource P}" />
                <Style><Setter TargetName="B" Property="Padding" Value="10" /></Style>
                <EdgeRow Gap="12" />
            </Grid>
            """);
        Assert.Equal(["Border#A.Margin=0,6", "Setter#B.Padding=10", "EdgeRow.Gap=12"], Spacings(d));
        Assert.False(OnGrid("0,6"));
        Assert.True(OnGrid("28, 24,-4,0"));
        Assert.False(OnGrid("auto"));
        Assert.Equal(["10", "8"], LineInCode().Matches("""DialogLook.Line(this, "Brand.Style.Text.Body", line, top: 10); DialogLook.Line(this, "S", p[i], i == 0 ? 0 : 8);""").Select(m => m.Groups["v"].Value));
    }
}
