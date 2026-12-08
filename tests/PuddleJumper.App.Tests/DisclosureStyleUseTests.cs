// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

/// <summary>
/// <c>Brand.Style.Disclosure</c> is the style of a <c>Disclosure</c> (an expander that is the header alone to a screen reader and to Tab, issue #24), and it is only a convention that
/// it is used on one: its target type is <c>Expander</c>, so a plain expander takes it too and brings the second name and the second tab stop back, and nothing else would notice. This
/// reads the XAML of every app and shared window in <c>src</c> and fails for any element that names the style and is not a <c>Disclosure</c>.
/// </summary>
public sealed partial class DisclosureStyleUseTests
{
    [GeneratedRegex(@"<(?<name>[A-Za-z][A-Za-z0-9:.]*)\b(?<attributes>[^<>]*?Brand\.Style\.Disclosure\b[^<>]*)>")]
    private static partial Regex ElementNamingTheStyle();

    private static string Repository()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src")) && Directory.Exists(Path.Combine(dir.FullName, "tests"))) { return dir.FullName; }
        }
        throw new InvalidOperationException("the repository's folder was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>The elements of some XAML text that name the style, as their tag names (what the style's own definition and a setter of it are, are not uses).</summary>
    internal static List<string> UsersOfTheStyle(string xaml) =>
        [.. ElementNamingTheStyle().Matches(xaml).Select(m => m.Groups["name"].Value).Where(name => name is not ("Setter" or "Style"))];

    [Fact]
    public void EveryUseOfTheDisclosureStyleInTheSourceIsOnADisclosure()
    {
        string root = Repository();
        List<string> wrong = [];
        int seen = 0;
        string separator = Path.DirectorySeparatorChar.ToString();
        foreach (string file in new[] { Path.Combine(root, "src"), Repo.Src("Sgc.Shell") }.SelectMany(dir => Directory.EnumerateFiles(dir, "*.xaml", SearchOption.AllDirectories)))   // the app's windows and the library's (the question window is the library's)
        {
            if (file.Contains(separator + "obj" + separator, StringComparison.Ordinal) || file.Contains(separator + "bin" + separator, StringComparison.Ordinal)) { continue; }
            foreach (string name in UsersOfTheStyle(File.ReadAllText(file)))
            {
                seen++;
                if (name != "Disclosure" && !name.EndsWith(":Disclosure", StringComparison.Ordinal)) { wrong.Add(Path.GetRelativePath(root, file) + ": <" + name + "> uses Brand.Style.Disclosure"); }
            }
        }
        Assert.True(seen >= 4, "only " + seen + " use(s) of the style were found in src (the main window, About, a question and the setup notice use it): the scan is not looking in the right place");
        Assert.True(wrong.Count == 0, "the style is for a Disclosure: it hides the expander from a screen reader and from Tab, which a plain Expander does not survive:\n" + string.Join("\n", wrong));
    }

    [Fact]
    public void TheScanFindsAPlainExpanderThatNamesTheStyle()
    {
        Assert.Equal(["Expander"], UsersOfTheStyle("<StackPanel><Expander Header=\"x\" Style=\"{DynamicResource Brand.Style.Disclosure}\" /></StackPanel>"));
        Assert.Equal(["d:Disclosure"], UsersOfTheStyle("<d:Disclosure\n   Header=\"x\"\n   Style=\"{StaticResource Brand.Style.Disclosure}\">"));
        Assert.Empty(UsersOfTheStyle("<Style x:Key=\"Brand.Style.Disclosure\" TargetType=\"Expander\">"));
        Assert.Empty(UsersOfTheStyle("<d:DisclosureHeader Style=\"{StaticResource Brand.Style.DisclosureHeader}\" />"));
    }
}
