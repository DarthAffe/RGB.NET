using Microsoft.AspNetCore.Components;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows the pieces of a sliced shape and asks for their ids, the cuts are dragged in the view.
/// </summary>
public partial class SlicePanel
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the layout of the sliced LED.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutDocument Document { get; set; } = null!;

    /// <summary>
    /// Gets or sets the shape that is sliced.
    /// </summary>
    [Parameter, EditorRequired]
    public SliceSession Slice { get; set; } = null!;

    /// <summary>
    /// Gets or sets what is called to replace the LED by its pieces.
    /// </summary>
    [Parameter]
    public EventCallback OnApply { get; set; }

    /// <summary>
    /// Gets or sets what is called if the LED is not sliced.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    #endregion
}
