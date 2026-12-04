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
/// is told so. The window can also be asked whether it is under a question (<see cref="IsHeld"/>), so that it does not close beneath it. It is not only the owner: Windows switches off every window of a
/// program under a dialog, so every window that is open under the question is held with it (issue #325).
/// </summary>
internal static class ModalOwner
{
    private sealed class State
    {
        internal int Holds;
        internal bool WasEnabled;
        internal object? Local = DependencyProperty.UnsetValue;   // what the content's own IsEnabled was set to before it was switched off (nothing, usually)
        internal IInputElement? Focus;
    }

    private static readonly ConditionalWeakTable<Window, State> Held = [];

    /// <summary>Whether a question, or a window waited for, is up over <paramref name="window"/> now.</summary>
    /// <param name="window">The window.</param>
    internal static bool IsHeld(Window? window) => window is not null && Held.TryGetValue(window, out State? state) && state.Holds > 0;

    /// <summary>
    /// Switches the content of <paramref name="owner"/>, and of every other window of the app that is open under the same question, off until the returned object is disposed, which puts all of it back as it
    /// was (and the keyboard where it was, when that is still somewhere it can be). Windows disables every window of a program under a dialog, not only its owner, and a screen reader reaches all of them:
    /// with Settings open and About shown over the main window, Settings' Cancel would otherwise close Settings under About. So the windows held are the owner's whole family (the window at the top of its
    /// owners, every window shown under that one, and any other visible window of the application), not only the owner. The window about to be shown is not visible yet, so it is never held.
    /// Nothing happens for no owner. Holds nest, each window counting its own: a window comes back when the last hold on it is disposed, in whatever order they are.
    /// </summary>
    /// <param name="owner">The window under the question, or null.</param>
    internal static IDisposable Hold(Window? owner)
    {
        if (owner is null) { return Nothing.Instance; }
        List<Release> holds = [];
        foreach (Window window in Family(owner))
        {
            if (HoldOne(window) is { } release) { holds.Add(release); }
        }
        return new Everything(holds);
    }

    /// <summary>The owner, every visible window under the window at the top of its owners (the main window, usually), and any other visible window of the application.</summary>
    private static List<Window> Family(Window owner)
    {
        Window top = owner;
        while (top.Owner is { } above) { top = above; }
        List<Window> family = [owner];
        void Add(Window window)
        {
            if (window.IsVisible && !family.Contains(window)) { family.Add(window); }
        }
        void AddWithOwned(Window window)
        {
            Add(window);
            foreach (Window owned in window.OwnedWindows) { AddWithOwned(owned); }
        }
        AddWithOwned(top);
        if (Application.Current is { } app)
        {
            foreach (Window window in app.Windows) { Add(window); }   // a window that belongs to no one is switched off under a dialog too
        }
        return family;
    }

    private static Release? HoldOne(Window window)
    {
        if (window.Content is not UIElement content) { return null; }
        State state = Held.GetOrCreateValue(window);
        if (state.Holds++ == 0)
        {
            state.WasEnabled = content.IsEnabled;
            state.Local = content.ReadLocalValue(UIElement.IsEnabledProperty);
            state.Focus = FocusManager.GetFocusedElement(window);   // a disabled control loses the keyboard; it is given back after
            content.IsEnabled = false;
        }
        return new Release(window, content, state);
    }

    private sealed class Release(Window owner, UIElement content, State state) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) { return; }
            _done = true;
            if (--state.Holds > 0) { return; }
            // exactly what it was: no value of its own again when it had none (it may have been off only because the window above it was), else the one it had
            if (ReferenceEquals(state.Local, DependencyProperty.UnsetValue)) { content.ClearValue(UIElement.IsEnabledProperty); } else { content.SetValue(UIElement.IsEnabledProperty, state.Local); }
            if (state.WasEnabled && state.Focus is UIElement { IsVisible: true, IsEnabled: true } element && owner.IsVisible) { _ = element.Focus(); }
            state.Focus = null;
            state.Local = DependencyProperty.UnsetValue;
        }
    }

    /// <summary>Everything one <see cref="Hold"/> switched off, put back together (the last held is the first given back).</summary>
    private sealed class Everything(List<Release> releases) : IDisposable
    {
        public void Dispose()
        {
            for (int i = releases.Count - 1; i >= 0; i--) { releases[i].Dispose(); }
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
