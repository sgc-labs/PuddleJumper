// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The contrast table in docs\design\puddle-jumper-design.md (section 4) is the pairings the tests check, worked out from the token files: a pairing added,
/// a colour changed or a row edited by hand shows here, so the table cannot say something the tokens do not.
/// </summary>
public sealed class ContrastTableTests
{
    private static string Hex(Color c) => string.Create(CultureInfo.InvariantCulture, $"#{c.R:X2}{c.G:X2}{c.B:X2}");

    private static Color Of(BrandMode mode, string token) => ((SolidColorBrush)BrandTheme.Tokens(mode)["Brand." + token]).Color;

    /// <summary>What is seen behind the drawing: a see-through token is laid on the surface it is used over.</summary>
    private static Color Back(BrandMode mode, BrandPairing p) => p.Under is { } under ? BrandContrast.Over(Of(mode, p.Background), Of(mode, under)) : Of(mode, p.Background);

    /// <summary>The table's rows as the tokens make them, in the order of <see cref="BrandContrast.Pairings"/>.</summary>
    private static List<string> Rows() =>
    [
        .. BrandContrast.Pairings.Select(p =>
        {
            Color lf = Of(BrandMode.Light, p.Foreground), lb = Back(BrandMode.Light, p), df = Of(BrandMode.Dark, p.Foreground), db = Back(BrandMode.Dark, p);
            return string.Create(CultureInfo.InvariantCulture,
                $"| `{p.Foreground}` {Hex(lf)} / {Hex(df)} | `{p.Background}` {Hex(lb)} / {Hex(db)} | {p.Use} | {BrandContrast.Ratio(lf, lb):0.00} | {BrandContrast.Ratio(df, db):0.00} | {p.Minimum} |");
        }),
    ];

    [Fact]
    public void DesignDocContrastTableMatchesTheTokens() => Sta.Run(() =>
    {
        string[] doc = File.ReadAllLines(Repo.File("docs/design/puddle-jumper-design.md"));
        int head = Array.FindIndex(doc, l => l.StartsWith("| Drawn | On | Used for |", StringComparison.Ordinal));
        Assert.True(head > 0, "the contrast table's header row is not in the design document");
        List<string> table = [.. doc.Skip(head + 2).TakeWhile(l => l.StartsWith('|'))];
        List<string> want = Rows();
        Assert.True(want.SequenceEqual(table), "the table should read:" + Environment.NewLine + string.Join(Environment.NewLine, want));
    });
}
