// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>What a person sees of an open window: its rectangle without the invisible borders Windows gives it. The library holds that to the screen.</summary>
internal static class SeenFrame
{
    internal static Rect Of(Window window)
    {
        double scale = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        HiddenBorder border = HiddenBorder.Of(new WindowInteropHelper(window).Handle);
        return new Rect(
            new Point(window.Left + (border.Left / scale), window.Top + (border.Top / scale)),
            new Point(window.Left + window.ActualWidth - (border.Right / scale), window.Top + window.ActualHeight - (border.Bottom / scale)));
    }
}
