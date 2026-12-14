using Microsoft.AspNetCore.Components;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// The tools of the view: select, pan, measure and adding LEDs.
/// </summary>
public partial class ToolRail
{
    #region Constants

    private static readonly ToolButton[] BUTTONS =
    [
        new(EditorTool.Select, "select", "Select, move and resize LEDs (V)"),
        new(EditorTool.Pan, "pan", "Pan the view (H, or hold Space)"),
        new(EditorTool.Measure, "measure", "Measure a distance, like on a photo (M)"),
        new(EditorTool.AddLed, "led", "Add a LED"),
        new(EditorTool.AddRow, "row", "Add a row of LEDs"),
        new(EditorTool.AddColumn, "column", "Add a column of LEDs"),
        new(EditorTool.AddGrid, "grid", "Add a grid of LEDs"),
        new(EditorTool.AddRing, "ring", "Add a ring of LEDs"),
        new(EditorTool.Pen, "pen", "Draw the shape of a new LED (P)")
    ];

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the chosen tool.
    /// </summary>
    [Parameter]
    public EditorTool Tool { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the layout can be changed, the tools that add LEDs and the pen are disabled otherwise.
    /// </summary>
    [Parameter]
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets what is called with a chosen tool.
    /// </summary>
    [Parameter]
    public EventCallback<EditorTool> OnTool { get; set; }

    #endregion

    private sealed record ToolButton(EditorTool Tool, string Icon, string Title);
}
