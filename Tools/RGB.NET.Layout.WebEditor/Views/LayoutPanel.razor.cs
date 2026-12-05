using Microsoft.AspNetCore.Components;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows the device of a layout and where the layout comes from.
/// </summary>
public partial class LayoutPanel
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the shown layout.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutDocument Document { get; set; } = null!;

    /// <summary>
    /// Gets or sets the opened images.
    /// </summary>
    [Parameter, EditorRequired]
    public ImageLibrary Images { get; set; } = null!;

    #endregion

    #region Methods

    private static string Count(int count, string name) => count == 1 ? $"1 {name}" : $"{count} {name}s";

    #endregion
}
