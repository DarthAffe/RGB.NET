using System;
using System.Collections.Immutable;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Asks for LEDs to add: one, a row, a column, a grid or a ring. They are placed by a click in the view and added to the shown variant.
/// </summary>
public partial class AddLedsPanel
{
    #region Constants

    private const string LENGTH_TITLE = "In mm, like 12.5, or in units, like 1.5u.";

    private static readonly (NewLedsKind Kind, string Icon, string Label)[] KINDS =
    [
        (NewLedsKind.Led, "led", "One LED"),
        (NewLedsKind.Row, "row", "A row, left to right"),
        (NewLedsKind.Column, "column", "A column, top to bottom"),
        (NewLedsKind.Grid, "grid", "A grid"),
        (NewLedsKind.Ring, "ring", "A ring")
    ];

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the layout the LEDs are added to.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutDocument Document { get; set; } = null!;

    /// <summary>
    /// Gets or sets the LEDs to add, the view places them.
    /// </summary>
    [Parameter, EditorRequired]
    public NewLeds Leds { get; set; } = null!;

    /// <summary>
    /// Gets or sets what is called after something of the LEDs was changed.
    /// </summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>
    /// Gets or sets what is called with another kind of LEDs.
    /// </summary>
    [Parameter]
    public EventCallback<NewLedsKind> OnKind { get; set; }

    /// <summary>
    /// Gets or sets what is called after the LEDs were added.
    /// </summary>
    [Parameter]
    public EventCallback<string?> OnAdded { get; set; }

    /// <summary>
    /// Gets or sets what is called if no LEDs are added.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    private string? _error;

    private string Title => Leds.Kind switch
    {
        NewLedsKind.Led => "Add a LED",
        NewLedsKind.Row => "Add a row",
        NewLedsKind.Column => "Add a column",
        NewLedsKind.Grid => "Add a grid",
        _ => "Add a ring"
    };

    // A suggestion replaces the whole text, so there are only suggestions for one id
    private string TypedId => Leds.Ids.Trim().AsSpan().ContainsAny(", ;") ? "" : Leds.Ids.Trim();

    #endregion

    #region Methods

    private async Task ChangedAsync()
    {
        _error = null;
        await OnChanged.InvokeAsync();
    }

    private async Task SetShapeAsync(Shape shape)
    {
        Leds.Shape = shape;
        await ChangedAsync();
    }

    private async Task AddAsync()
    {
        if (Document.View is not { } view) return;

        ImmutableArray<LedLayout> leds = Leds.Create(view.Unit, out _error);
        _error ??= Document.Add(leds);
        if (_error == null)
            await OnAdded.InvokeAsync(null);
    }

    #endregion
}
