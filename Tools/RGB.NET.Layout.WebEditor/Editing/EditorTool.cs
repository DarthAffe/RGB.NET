namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents what the pointer does in the view.
/// </summary>
public enum EditorTool
{
    /// <summary>
    /// Selects, moves and resizes LEDs.
    /// </summary>
    Select,

    /// <summary>
    /// Pans the view.
    /// </summary>
    Pan,

    /// <summary>
    /// Measures distances.
    /// </summary>
    Measure,

    /// <summary>
    /// Places a new LED.
    /// </summary>
    AddLed,

    /// <summary>
    /// Places a new row.
    /// </summary>
    AddRow,

    /// <summary>
    /// Places a new column.
    /// </summary>
    AddColumn,

    /// <summary>
    /// Places a new grid.
    /// </summary>
    AddGrid,

    /// <summary>
    /// Places a new ring.
    /// </summary>
    AddRing,

    /// <summary>
    /// Edits the points and curves of the shape of the selected LED.
    /// </summary>
    EditShape,

    /// <summary>
    /// Draws the shape of a new LED.
    /// </summary>
    Pen,

    /// <summary>
    /// Slices the shape of the selected LED into LEDs.
    /// </summary>
    Slice,

    /// <summary>
    /// Edits the points and curves of the outline of the device.
    /// </summary>
    EditOutline
}

/// <summary>
/// Offers what the tools add.
/// </summary>
public static class EditorTools
{
    #region Methods

    /// <summary>
    /// Gets the kind of LEDs a tool adds.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <returns>The kind of LEDs, <c>null</c> if the tool adds none.</returns>
    public static NewLedsKind? GetNewLedsKind(this EditorTool tool)
        => tool switch
        {
            EditorTool.AddLed => NewLedsKind.Led,
            EditorTool.AddRow => NewLedsKind.Row,
            EditorTool.AddColumn => NewLedsKind.Column,
            EditorTool.AddGrid => NewLedsKind.Grid,
            EditorTool.AddRing => NewLedsKind.Ring,
            _ => null
        };

    /// <summary>
    /// Gets the tool that adds a kind of LEDs.
    /// </summary>
    /// <param name="kind">The kind of LEDs.</param>
    /// <returns>The tool.</returns>
    public static EditorTool GetTool(this NewLedsKind kind)
        => kind switch
        {
            NewLedsKind.Led => EditorTool.AddLed,
            NewLedsKind.Row => EditorTool.AddRow,
            NewLedsKind.Column => EditorTool.AddColumn,
            NewLedsKind.Grid => EditorTool.AddGrid,
            _ => EditorTool.AddRing
        };

    #endregion
}
