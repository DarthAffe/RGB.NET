using Microsoft.AspNetCore.Components;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows the selected LED.
/// </summary>
public partial class LedPanel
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

    // A LED is only shown if there is a view
    private Size Unit => Document.View?.Unit ?? default;

    #endregion

    #region Methods

    private string? ImageState(string path) => Images.Resolve(path) == null ? " (not opened)" : null;

    #endregion
}
