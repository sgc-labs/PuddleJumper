// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Media;

namespace PuddleJumper.App.Tests.Design;

/// <summary>The drawn (visual) tree of a window, which includes what a control's template puts inside it (the logical tree does not).</summary>
internal static class DrawnTree
{
    /// <summary>Everything below <paramref name="root"/> in the drawn tree, in document order.</summary>
    /// <param name="root">Where to start.</param>
    internal static IEnumerable<DependencyObject> Below(DependencyObject root)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (root is not Visual and not System.Windows.Media.Media3D.Visual3D) { yield break; }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject inner in Below(child)) { yield return inner; }
        }
    }

    /// <summary>The parents of <paramref name="node"/> in the drawn tree, nearest first.</summary>
    /// <param name="node">Where to start.</param>
    internal static IEnumerable<DependencyObject> Ancestors(DependencyObject node)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (DependencyObject? up = VisualTreeHelper.GetParent(node); up is not null; up = VisualTreeHelper.GetParent(up)) { yield return up; }
    }
}
