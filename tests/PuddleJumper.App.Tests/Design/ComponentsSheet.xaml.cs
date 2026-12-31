// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>Every component of the design system on one sheet (gallery only).</summary>
public partial class ComponentsSheet : UserControl
{
    /// <summary>The tokens shown as swatches, in the order the design document lists them.</summary>
    internal static readonly string[] Swatched =
    [
        "Window", "Card", "Well", "Header", "Text", "TextSecondary", "HeaderText", "HeaderMuted", "AccentText", "DangerText",
        "Accent", "AccentHover", "OnAccent", "Focus", "BorderControl", "Border", "Good", "Paused", "Warning", "Problem",
    ];

    /// <summary>Makes the sheet.</summary>
    public ComponentsSheet()
    {
        InitializeComponent();
        ABanner.Mark = Scenes.Mark((double)FindResource("Brand.Size.Mark.About"));
        AVersion.Text = "Version " + AboutWindow.VersionOf(typeof(AboutWindow).Assembly);   // the version this build is, as About shows it
        ProxyView view = new ProxyStatus().Show(ConnectionsScenes.Full, ConnectionsScenes.Taken);
        ADays.Show(ConnectionNumbers.Of(view, countsOn: true).Days ?? [], ConnectionsScenes.Taken.Date);
        AStrip.Follow(new Offer());
        foreach (string name in Swatched)
        {
            Border chip = new() { Width = 40, Height = 28, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
            chip.SetResourceReference(Border.BackgroundProperty, "Brand." + name);
            chip.SetResourceReference(Border.BorderBrushProperty, "Brand.BorderControl");
            TextBlock label = new() { Text = name, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Style = (Style)FindResource("Brand.Style.Text.Caption") };
            StackPanel cell = new() { Orientation = Orientation.Horizontal, Width = 168, Margin = new Thickness(0, 0, 0, 8) };
            cell.Children.Add(chip);
            cell.Children.Add(label);
            ASwatches.Children.Add(cell);
        }
    }

    private sealed class Offer : INotice
    {
        public NoticeWords? Words { get; } = new("Version 1.2.3 is out.", new NoticeLink("Get it", "version 1.2.3"));

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public void Press(NoticeLink link) { }
    }
}
