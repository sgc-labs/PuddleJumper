// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The confirmation questions and notices as the real windows draw them (not the mock-ups), in every colour set.
/// Set <c>PJ_DESIGN_OUT</c> to a folder to write <c>real-confirm-*.png</c>; without it the
/// tests only check that the windows draw in every set, the high contrast one with Windows' own colours stood in.
/// </summary>
public sealed class DialogWindowPictureTests
{
    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>Gives a window built in a high contrast set the colours of "High contrast black", which a test cannot switch on for real.</summary>
    private static void StandIn(Window w, BrandMode mode)
    {
        if (mode != BrandMode.HighContrast)
        {
            Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);   // the Windows look the app wears, as the Settings pictures do
            return;
        }
        foreach ((object key, System.Windows.Media.Color colour) in Scenes.HighContrastBlack)
        {
            w.Resources[key] = colour;
        }
    }

    private static string FileName(string name) => System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    private static void Draw(Window w, BrandMode mode, string name, int text = 100)
    {
        using IDisposable size = TextScale.Force(text);
        StandIn(w, mode);
        Looks.ShowOutOfSight(w);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        PictureChecks.AssertDrawnAndLegible(w, picture, $"{name}-{Scenes.Slug(mode)}-{text}");
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"{name}-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
        w.Close();
    }

    private static ConfirmWindow Question(ConfirmCopy copy, double most = double.PositiveInfinity) =>
        Scenes.AsInTheApp(() => new ConfirmWindow(PjMain.AppName, copy) { MaxHeight = most });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealConfirmationsDrawInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        foreach ((string name, ConfirmCopy copy, bool open) in Confirmations())
        {
            ConfirmWindow w = Question(copy);
            w.AMore.IsExpanded = open;
            Draw(w, mode, name);
        }
        foreach ((string name, UninstallNotice said) in new[]
        {
            ("real-confirm-notice", AppUninstall.PressUninstall),
            ("real-confirm-notice-fix", AppUninstall.CouldNotStart),
        })
        {
            Draw(Scenes.AsInTheApp(() => ConfirmWindow.Notice(PjMain.AppName, said.Statement, said.Text, said.Fix)), mode, name);
        }
        foreach ((string name, RefusalFixes.FixNotOpened said) in new[]
        {
            ("real-confirm-notice-page", RefusalFixes.PageNotOpened),
            ("real-confirm-notice-security", RefusalFixes.SecurityNotOpened),
        })
        {
            Draw(Scenes.AsInTheApp(() => ConfirmWindow.Notice(PjMain.AppName, said.Statement, said.Line, null, said.Address)), mode, name);
        }
    });

    /// <summary>The confirmations drawn, each by its picture's name, with its Learn more closed or open: two on their own, then every question the app really asks both ways.</summary>
    private static IEnumerable<(string Name, ConfirmCopy Copy, bool Open)> Confirmations()
    {
        yield return ("real-confirm", ConfirmWords.CloseUnsaved, false);
        yield return ("real-confirm-remove-app-open", ConfirmWords.RemoveApp(), true);
        yield return ("real-confirm-countries", ConfirmWords.UpdateCountries("Update the list of countries"), false);
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)
        {
            yield return ("real-confirm-" + FileName(q.Name), q.Copy, false);
            yield return ("real-confirm-" + FileName(q.Name) + "-open", q.Copy, true);
        }
    }

    /// <summary>
    /// The words of the confirmations drawn here, for the audit (sgc-shared#214): with <c>PJ_DESIGN_OUT</c> set, <c>confirm.md</c> holds each one's window title,
    /// question, line, buttons and Learn more under its picture's name, from the same <see cref="ConfirmCopy"/> the window is given. The audit is then shown a few
    /// confirmations as pictures and the rest as their words.
    /// </summary>
    [Fact]
    public void TheConfirmationWordingIsWrittenForTheAudit()
    {
        List<(string Name, ConfirmCopy Copy, bool Open)> drawn = [.. Confirmations()];
        Assert.Equal(drawn.Count, drawn.Select(d => d.Name).Distinct(StringComparer.Ordinal).Count());
        StringBuilder text = new("# Confirmation wording\n");
        foreach ((string name, ConfirmCopy copy, bool open) in drawn)
        {
            text.Append('\n').Append("## ").Append(name).Append("\n\n");
            text.Append("- Window title: ").Append(PjMain.AppName).Append('\n');
            text.Append("- Question: ").Append(copy.Question).Append('\n');
            if (!string.IsNullOrWhiteSpace(copy.Line)) { text.Append("- Line: ").Append(copy.Line).Append('\n'); }
            text.Append("- Buttons: ").Append(copy.Yes).Append(", ").Append(copy.No).Append('\n');
            if (!string.IsNullOrWhiteSpace(copy.More)) { text.Append("- Learn more: ").Append(open ? copy.More : "closed").Append('\n'); }
        }
        if (Scenes.OutFolder is { } folder) { System.IO.File.WriteAllText(System.IO.Path.Join(folder, "confirm.md"), text.ToString()); }
    }

    /// <summary>A small work area (as on CI's screen): the text scrolls, the buttons stay whole below it, and what is in view is drawn with its contrast.</summary>
    [Fact]
    public void SmallWindowsDrawScrollAndKeepTheButtonsInView() => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(BrandMode.Light);
        ConfirmCopies.Real tor = ConfirmCopies.Questions.First(q => q.Name == "Tor unreadable warning");
        ConfirmWindow warning = Question(tor.Copy, 240);
        Draw(warning, BrandMode.Light, "real-confirm-small");
        ConfirmWindow again = Question(tor.Copy, 240);
        Looks.ShowOutOfSight(again);
        Assert.Contains(Looks.Walk(again).OfType<System.Windows.Controls.ScrollViewer>(), s => s.ScrollableHeight > 0);   // it really scrolls here
        Assert.True(again.ANo.TransformToAncestor(again).TransformBounds(new Rect(again.ANo.RenderSize)).Bottom <= again.RenderSize.Height);   // the buttons are not scrolled away
        again.Close();
    });

    [Fact]
    public void TheRealWindowsAlsoDrawAtTheLargestText() => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(BrandMode.Light);
        ConfirmWindow open = Question(ConfirmWords.RemoveApp());
        open.AMore.IsExpanded = true;
        Draw(open, BrandMode.Light, "real-confirm-225", 225);
    });

    /// <summary>The Tor warnings, the longest questions, with the biggest text on a small screen: the buttons stay in sight.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void TheTorWarningsKeepTheirButtonsInSightAtTheLargestText(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        using IDisposable size = TextScale.Force(225);
        foreach ((string name, string warning) in new[]
        {
            ("bridge", TorOnPc.BridgeWarning),
            ("unreadable", TorOnPc.UnreadableWarning),
            ("not-checked", TorOnPc.CouldNotCheckWarning),
            ("found-after-all", TorOnPc.FoundAfterAllWarning),
        })
        {
            ConfirmWindow w = Question(ConfirmWords.TorOnThisPc(warning), 720);
            StandIn(w, mode);
            Looks.ShowOutOfSight(w);
            foreach (FrameworkElement button in new FrameworkElement[] { w.AYes, w.ANo })
            {
                Rect at = button.TransformToAncestor(w).TransformBounds(new Rect(button.RenderSize));
                Assert.True(new Rect(w.RenderSize).Contains(at), $"{name}: {at} in {w.RenderSize}");
            }
            Draw(w, mode, $"real-confirm-tor-{name}-225", 225);
        }
    });
}
