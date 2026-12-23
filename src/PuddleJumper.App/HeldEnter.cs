// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Input;

namespace PuddleJumper.App;

/// <summary>
/// Enter pressed once and held presses one button, once. A button takes each repeat of the key as a press of its own, so where a press moves the keyboard,
/// changes what the button does, or opens or closes a window, the repeats would press whatever is there next.
/// </summary>
internal static class HeldEnter
{
    /// <summary>Has <paramref name="window"/> pass over the repeats of a held Enter, also of one that was pressed in another window of the app.</summary>
    internal static void PressesOnce(Window window) => window.PreviewKeyDown += static (_, e) => e.Handled |= e is { Key: Key.Enter, IsRepeat: true };
}
