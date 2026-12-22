// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The setup notice and the confirmation questions as the real windows draw them (not the mock-ups), so the pictures can be compared with
/// <c>docs/design/dialogs-*.png</c>. Set <c>PJ_DESIGN_OUT</c> to a folder to write <c>real-setup-notice-*.png</c> and <c>real-confirm-*.png</c>; without it the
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
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Combine(folder, $"{name}-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
        w.Close();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealSetupNoticeDrawsInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);   // before the window is made: its mark is drawn in one colour there
        Draw(new SetupNoticeWindow(), mode, "real-setup-notice");
        SetupNoticeWindow open = new();
        open.AExact.IsExpanded = true;
        Draw(open, mode, "real-setup-notice-open");
        Func<bool>? edition = RealPc.TestHomeEdition;   // Windows Home, which has no speed limit to speak of
        RealPc.TestHomeEdition = () => true;
        try
        {
            SetupNoticeWindow home = new();
            home.AExact.IsExpanded = true;
            Draw(home, mode, "real-setup-notice-home-open");
        }
        finally
        {
            RealPc.TestHomeEdition = edition;
        }
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealConfirmationsDrawInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(mode);
        foreach ((string name, ConfirmCopy copy, bool open) in Confirmations())
        {
            ConfirmWindow w = new(PuddleJumper.App.MainWindow.AppName, copy);
            w.AMore.IsExpanded = open;
            Draw(w, mode, name);
        }
        Draw(ConfirmWindow.Notice(PuddleJumper.App.MainWindow.AppName, AppUninstall.PressUninstall.Statement, AppUninstall.PressUninstall.Text, AppUninstall.PressUninstall.Fix), mode, "real-confirm-notice");
        Draw(ConfirmWindow.Notice(PuddleJumper.App.MainWindow.AppName, AppUninstall.CouldNotStart.Statement, AppUninstall.CouldNotStart.Text, AppUninstall.CouldNotStart.Fix), mode, "real-confirm-notice-fix");
    });

    /// <summary>The confirmations drawn, each by its picture's name, with its Learn more closed or open: two on their own, then every question the app really asks both ways.</summary>
    private static IEnumerable<(string Name, ConfirmCopy Copy, bool Open)> Confirmations()
    {
        yield return ("real-confirm", ConfirmWords.RemoveSharing, false);
        yield return ("real-confirm-remove-app-open", ConfirmWords.RemoveApp(UninstallKind.Package), true);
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
            text.Append("- Window title: ").Append(PuddleJumper.App.MainWindow.AppName).Append('\n');
            text.Append("- Question: ").Append(copy.Question).Append('\n');
            if (!string.IsNullOrWhiteSpace(copy.Line)) { text.Append("- Line: ").Append(copy.Line).Append('\n'); }
            text.Append("- Buttons: ").Append(copy.Yes).Append(", ").Append(copy.No).Append('\n');
            if (!string.IsNullOrWhiteSpace(copy.More)) { text.Append("- Learn more: ").Append(open ? copy.More : "closed").Append('\n'); }
        }
        if (Scenes.OutFolder is { } folder) { System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "confirm.md"), text.ToString()); }
    }

    /// <summary>A small work area (as on CI's screen): the text scrolls, the buttons stay whole below it, and what is in view is drawn with its contrast.</summary>
    [Fact]
    public void SmallWindowsDrawScrollAndKeepTheButtonsInView() => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(BrandMode.Light);
        SetupNoticeWindow notice = new() { MaxHeight = 320 };
        notice.AExact.IsExpanded = true;
        Draw(notice, BrandMode.Light, "real-setup-notice-small");
        ConfirmCopies.Real tor = ConfirmCopies.Questions.First(q => q.Name == "Tor unreadable warning");
        ConfirmWindow warning = new(PuddleJumper.App.MainWindow.AppName, tor.Copy) { MaxHeight = 240 };
        Draw(warning, BrandMode.Light, "real-confirm-small");
        SetupNoticeWindow again = new() { MaxHeight = 320 };
        again.AExact.IsExpanded = true;
        Looks.ShowOutOfSight(again);
        Assert.True(again.AScroll.ScrollableHeight > 0);                    // it really scrolls here
        Assert.Same(again.AHeading, Looks.Focused(again));                  // the keyboard starts on the question, so a first Enter agrees to nothing
        Assert.True(again.ASetUp.TransformToAncestor(again).TransformBounds(new Rect(again.ASetUp.RenderSize)).Bottom <= again.RenderSize.Height);   // the buttons are not scrolled away
        again.Close();
    });

    [Fact]
    public void TheRealWindowsAlsoDrawAtTheLargestText() => Sta.Run(() =>
    {
        using IDisposable forced = BrandTheme.Force(BrandMode.Light);
        Draw(new SetupNoticeWindow(), BrandMode.Light, "real-setup-notice-225", 225);
        ConfirmWindow open = new(PuddleJumper.App.MainWindow.AppName, ConfirmWords.RemoveApp(UninstallKind.Package));
        open.AMore.IsExpanded = true;
        Draw(open, BrandMode.Light, "real-confirm-225", 225);
    });
}
