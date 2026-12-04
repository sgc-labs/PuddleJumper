// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;

namespace PuddleJumper.App;

/// <summary>
/// What a window under a question (or under a window that is shown over it and waited for) does while it is up (issue #311). Windows disables the owner of a dialog, but UI Automation (a screen reader, a
/// voice control) still reports the owner's buttons as enabled and presses them: Settings' Cancel pressed under its own question closed Settings, the question was left without a window under it, and the
/// main window then never opened Settings again. So the owner's content is switched off in WPF too, for as long as the question is up: nothing in it is enabled, so nothing can be invoked, and a screen reader
/// is told so. The window can also be asked whether it is under a question (<see cref="IsHeld"/>), so that it does not close beneath it.
/// </summary>
internal static class ModalOwner
{
    private sealed class State
    {
        internal int Holds;
        internal bool WasEnabled;
        internal IInputElement? Focus;
    }

    private static readonly ConditionalWeakTable<Window, State> Held = [];

    /// <summary>Whether a question, or a window waited for, is up over <paramref name="window"/> now.</summary>
    /// <param name="window">The window.</param>
    internal static bool IsHeld(Window? window) => window is not null && Held.TryGetValue(window, out State? state) && state.Holds > 0;

    /// <summary>
    /// Switches the content of <paramref name="owner"/> off until the returned object is disposed, which puts it back as it was (and the keyboard where it was, when that is still somewhere it can be).
    /// Nothing happens for no owner. Holds nest: the content comes back when the last is disposed.
    /// </summary>
    /// <param name="owner">The window under the question, or null.</param>
    internal static IDisposable Hold(Window? owner)
    {
        if (owner?.Content is not UIElement content) { return Nothing.Instance; }
        State state = Held.GetOrCreateValue(owner);
        if (state.Holds++ == 0)
        {
            state.WasEnabled = content.IsEnabled;
            state.Focus = FocusManager.GetFocusedElement(owner);   // a disabled control loses the keyboard; it is given back after
            content.IsEnabled = false;
        }
        return new Release(owner, content, state);
    }

    private sealed class Release(Window owner, UIElement content, State state) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) { return; }
            _done = true;
            if (--state.Holds > 0) { return; }
            if (state.WasEnabled) { content.ClearValue(UIElement.IsEnabledProperty); } else { content.IsEnabled = false; }   // back to what it was: no local value of true left behind
            if (state.WasEnabled && state.Focus is UIElement { IsVisible: true, IsEnabled: true } element && owner.IsVisible) { _ = element.Focus(); }
            state.Focus = null;
        }
    }

    private sealed class Nothing : IDisposable
    {
        internal static readonly Nothing Instance = new();

        public void Dispose()
        {
        }
    }
}
