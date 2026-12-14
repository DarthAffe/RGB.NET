using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RGB.NET.Samples;

/// <summary>
/// Contains helpers creating the controls used by the panels of the Avalonia samples.
/// </summary>
internal static class Ui
{
    #region Methods

    public static TextBlock Header(string text) => new() { Text = text, FontWeight = FontWeight.SemiBold, FontSize = 15, Margin = new Thickness(0, 12, 0, 4) };

    public static TextBlock Hint(string text = "") => new() { Text = text, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap };

    public static Button Button(string text, Action click)
    {
        Button button = new() { Content = text };
        button.Click += (_, _) => click();
        return button;
    }

    public static WrapPanel Buttons(params Control[] buttons)
    {
        WrapPanel panel = new() { ItemSpacing = 4, LineSpacing = 4 };
        panel.Children.AddRange(buttons);
        return panel;
    }

    public static NumericUpDown Number(double minimum, double maximum, double increment, string format)
        => new() { Minimum = (decimal)minimum, Maximum = (decimal)maximum, Increment = (decimal)increment, FormatString = format, Value = 0 };

    public static Slider Slider(double minimum, double maximum, double value) => new() { Minimum = minimum, Maximum = maximum, Value = value };

    public static Grid Labeled(string label, Control control)
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("110,*") };
        TextBlock text = new() { Text = label, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(control, 1);
        grid.Children.Add(text);
        grid.Children.Add(control);
        return grid;
    }

    #endregion
}
