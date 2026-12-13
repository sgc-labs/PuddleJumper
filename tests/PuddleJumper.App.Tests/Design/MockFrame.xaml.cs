// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;

namespace PuddleJumper.App.Tests.Design;

/// <summary>A window as Windows 11 draws it (title bar, caption buttons, rounded frame) around a mock-up, for the gallery's pictures only.</summary>
public partial class MockFrame : UserControl
{
    /// <summary>Makes the frame.</summary>
    /// <param name="title">The title bar's text.</param>
    /// <param name="body">What the window holds.</param>
    /// <param name="hideTitle">True when the window's brand header already says the name (the title bar's text is then drawn in the bar's own colour).</param>
    /// <param name="resize">The window's own ResizeMode: Windows draws Close alone for NoResize, and Maximize greyed for CanMinimize.</param>
    public MockFrame(string title, FrameworkElement body, bool hideTitle = false, ResizeMode resize = ResizeMode.CanResize)
    {
        InitializeComponent();
        ATitle.Text = title;
        if (resize == ResizeMode.NoResize)
        {
            AMinimise.Visibility = Visibility.Collapsed;
            AMaximise.Visibility = Visibility.Collapsed;
        }
        else if (resize == ResizeMode.CanMinimize)
        {
            AMaximise.Opacity = 0.4;
        }
        if (hideTitle) { ATitle.SetResourceReference(TextBlock.ForegroundProperty, "Brand.Header"); }
        ABody.Content = body;
        SizeChanged += (_, e) => AClip.Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height);
    }
}
