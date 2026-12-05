using System.Globalization;
using Microsoft.AspNetCore.Components;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows and changes the device of a layout and shows where the layout comes from.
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

    /// <summary>
    /// Gets or sets what is called after the layout changed, with the reason a change could not be made or <c>null</c>.
    /// </summary>
    [Parameter]
    public EventCallback<string?> OnChanged { get; set; }

    // The facts are shown until the device is edited
    private bool _isEditing;

    #endregion

    #region Methods

    private static string Count(int count, string name) => count == 1 ? $"1 {name}" : $"{count} {name}s";

    // Like it is typed, "19.05" or "19.05 × 17"
    private static string UnitText(Size unit)
        => unit.Width == unit.Height
               ? unit.Width.ToString(CultureInfo.InvariantCulture)
               : $"{unit.Width.ToString(CultureInfo.InvariantCulture)} × {unit.Height.ToString(CultureInfo.InvariantCulture)}";

    #endregion
}
