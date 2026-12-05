using Microsoft.AspNetCore.Components;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Draws an icon in the color of the text.
/// </summary>
public partial class Icon
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the name of the icon, like "open" or "undo".
    /// </summary>
    [Parameter, EditorRequired]
    public string Name { get; set; } = "";

    /// <summary>
    /// Gets or sets the size in px.
    /// </summary>
    [Parameter]
    public int Size { get; set; } = 16;

    #endregion
}
