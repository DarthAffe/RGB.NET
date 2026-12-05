using System;
using System.Collections.Immutable;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Asks for LEDs to add: one, a row, a column, a grid or a ring. They are added to the shown variant.
/// </summary>
public partial class AddLedsDialog
{
    #region Constants

    private const string LENGTH_TITLE = "In mm, like 12.5, or in units, like 1.5u.";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the layout the LEDs are added to.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutDocument Document { get; set; } = null!;

    /// <summary>
    /// Gets or sets the left the LEDs are added at, like "1.5u".
    /// </summary>
    [Parameter]
    public string X { get; set; } = "0";

    /// <summary>
    /// Gets or sets the top the LEDs are added at, like "1.5u".
    /// </summary>
    [Parameter]
    public string Y { get; set; } = "0";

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

    private readonly NewLeds _leds = new();
    private string? _error;

    // A suggestion replaces the whole text, so there are only suggestions for one id
    private string TypedId => _leds.Ids.Trim().AsSpan().ContainsAny(", ;") ? "" : _leds.Ids.Trim();

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        _leds.X = X;
        _leds.Y = Y;
    }

    private async Task AddAsync()
    {
        if (Document.View is not { } view) return;

        ImmutableArray<LedLayout> leds = _leds.Create(view.Unit, out _error);
        _error ??= Document.Add(leds);
        if (_error == null)
            await OnAdded.InvokeAsync(null);
    }

    #endregion
}
