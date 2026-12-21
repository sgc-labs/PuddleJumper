// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Media;
using PuddleJumper.App.Tests.Design;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The three looks a layout test proves a fit in: light, dark and high contrast. High contrast is the tightest, as the window's edge
/// (<c>Brand.WindowEdge</c>) is 2 a side there and 0 in the others, so a fit proved in light alone can still wrap or clip in it.
/// </summary>
internal static class PjLooks
{
    public static readonly BrandMode[] All = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>Puts the process in that look before a window is made: the family's colours and, for high contrast, Windows' high contrast setting.</summary>
    public static IDisposable Force(BrandMode mode)
    {
        IDisposable theme = BrandTheme.Force(mode);
        IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        return new Both(theme, high);
    }

    /// <summary>Gives a window made under <see cref="Force"/> the colours of that look, as the app has them: Fluent's light or dark, or the high contrast black table.</summary>
    public static void Dress(Window w, BrandMode mode)
    {
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
        }
        else
        {
            Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);
        }
    }

    /// <summary>Runs a test's body once in each look, the process put in that look before the body makes its windows, and names the look a failure was in.</summary>
    public static void Each(Action<BrandMode> body)
    {
        foreach (BrandMode mode in All)
        {
            using IDisposable look = Force(mode);
            try { body(mode); }
            catch (Exception e) { throw new Xunit.Sdk.XunitException("In " + mode + ": " + e.Message, e); }
        }
    }

    /// <summary>The Fluent theme a look's window is laid over (high contrast keeps the dark one under its own colours).</summary>
    public static Looks.Theme Fluent(BrandMode mode) => mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark;

    private sealed class Both(IDisposable first, IDisposable second) : IDisposable
    {
        public void Dispose()
        {
            second.Dispose();
            first.Dispose();
        }
    }
}
