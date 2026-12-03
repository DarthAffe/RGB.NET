using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace RGB.NET.Samples.LayoutEditor;

/// <inheritdoc />
/// <summary>
/// Represents a dialog asking to confirm an action. It returns <c>true</c> if it is confirmed.
/// </summary>
internal sealed class ConfirmDialog : Window
{
    #region Constructors

    public ConfirmDialog(string message, string confirm)
    {
        Title = "RGB.NET Layout Editor";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        WrapPanel buttons = Ui.Buttons(Ui.Button(confirm, () => Close(true)), Ui.Button("Cancel", () => Close(false)));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;

        StackPanel panel = new() { Spacing = 16, Margin = new Thickness(20), MaxWidth = 400 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        panel.Children.Add(buttons);
        Content = panel;
    }

    #endregion
}
