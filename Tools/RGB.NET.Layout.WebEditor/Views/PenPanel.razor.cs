using Microsoft.AspNetCore.Components;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Asks for the id of a LED whose shape is drawn with the pen in the view, the LED is added to the shown variant once the shape is closed.
/// </summary>
public partial class PenPanel
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the layout the LED is added to.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutDocument Document { get; set; } = null!;

    /// <summary>
    /// Gets or sets the drawn shape.
    /// </summary>
    [Parameter, EditorRequired]
    public PenDrawing Pen { get; set; } = null!;

    /// <summary>
    /// Gets or sets what is called to add the LED.
    /// </summary>
    [Parameter]
    public EventCallback OnAdd { get; set; }

    /// <summary>
    /// Gets or sets what is called if no LED is added.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    private string Status => Pen switch
    {
        { IsClosed: true } => "The shape is closed.",
        { Nodes.Count: 0 } => "No points yet.",
        { CanClose: false } => $"{Pen.Nodes.Count} of at least 3 points.",
        _ => $"{Pen.Nodes.Count} points."
    };

    #endregion
}
