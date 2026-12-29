// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

/// <summary>
/// <c>Brand.Style.Disclosure</c> is the style of a <c>Disclosure</c> (an expander that is the header alone to a screen reader and to Tab), and it is only a convention that
/// it is used on one: its target type is <c>Expander</c>, so a plain expander takes it too and brings the second name and the second tab stop back, and nothing else would notice. This
/// reads the XAML of every app and shared window in <c>src</c> and fails for any element that names the style and is not a <c>Disclosure</c>.
/// About's sections are the header alone: <c>Brand.Style.DisclosureHeader</c> takes any toggle button, and only a <c>DisclosureHeader</c> says that it is open, so it is held the same way.
/// </summary>
public sealed partial class DisclosureStyleUseTests
{
    [GeneratedRegex(@"<(?<name>[A-Za-z][A-Za-z0-9:.]*)\b[^<>]*?Brand\.Style\.(?<style>Disclosure(Header)?)\b[^<>]*>")]
    private static partial Regex ElementNamingTheStyle();

    private static string Repository()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Join(dir.FullName, "src")) && Directory.Exists(Path.Join(dir.FullName, "tests"))) { return dir.FullName; }
        }
        throw new InvalidOperationException("the repository's folder was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>The elements of some XAML text that name one of the two styles, by their tag names (what the style's own definition and a setter of it are, are not uses).</summary>
    internal static List<string> UsersOfTheStyle(string xaml, string style = "Disclosure") =>
        [.. ElementNamingTheStyle().Matches(xaml).Where(m => m.Groups["style"].Value == style).Select(m => m.Groups["name"].Value).Where(name => name is not ("Setter" or "Style"))];

    [Theory]
    [InlineData("Disclosure", 2, "a question and the progress window")]
    [InlineData("DisclosureHeader", 4, "About's two sections and the shared styles")]
    public void OnlyADisclosureUsesTheDisclosureStyle(string style, int least, string where)
    {
        string root = Repository();
        List<string> wrong = [];
        int seen = 0;
        string separator = Path.DirectorySeparatorChar.ToString();
        foreach (string file in new[] { Path.Join(root, "src"), Repo.Src("Sgc.Shell") }.SelectMany(dir => Directory.EnumerateFiles(dir, "*.xaml", SearchOption.AllDirectories)))   // the app's windows and the library's (the question window is the library's)
        {
            if (file.Contains(separator + "obj" + separator, StringComparison.Ordinal) || file.Contains(separator + "bin" + separator, StringComparison.Ordinal)) { continue; }
            foreach (string name in UsersOfTheStyle(File.ReadAllText(file), style))
            {
                seen++;
                if (name != style && !name.EndsWith(":" + style, StringComparison.Ordinal)) { wrong.Add(Path.GetRelativePath(root, file) + ": <" + name + "> uses Brand.Style." + style); }
            }
        }
        Assert.True(seen >= least, "only " + seen + " use(s) of the style were found in src (" + where + " use it): the scan is not looking in the right place");
        Assert.True(wrong.Count == 0, "the style is for the family's own " + style + ": a plain expander or toggle button in it is not told rightly to a screen reader:\n" + string.Join("\n", wrong));
    }

    [Fact]
    public void TheScanFindsAPlainExpanderThatNamesTheStyle()
    {
        Assert.Equal(["Expander"], UsersOfTheStyle("<StackPanel><Expander Header=\"x\" Style=\"{DynamicResource Brand.Style.Disclosure}\" /></StackPanel>"));
        Assert.Equal(["d:Disclosure"], UsersOfTheStyle("<d:Disclosure\n   Header=\"x\"\n   Style=\"{StaticResource Brand.Style.Disclosure}\">"));
        Assert.Empty(UsersOfTheStyle("<Style x:Key=\"Brand.Style.Disclosure\" TargetType=\"Expander\">"));
        Assert.Empty(UsersOfTheStyle("<d:DisclosureHeader Style=\"{StaticResource Brand.Style.DisclosureHeader}\" />"));
        Assert.Equal(["ToggleButton"], UsersOfTheStyle("<ToggleButton Style=\"{StaticResource Brand.Style.DisclosureHeader}\" />", "DisclosureHeader"));
    }
}
