using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows and changes the selected LEDs.
/// </summary>
public partial class LedPanel
{
    #region Constants

    private static readonly LedLength[] LENGTHS = [LedLength.X, LedLength.Y, LedLength.Width, LedLength.Height];

    private static readonly (Shape Shape, string Label)[] SHAPES = [(Shape.Rectangle, "Rectangle"), (Shape.Circle, "Circle"), (Shape.Custom, "Path")];

    #endregion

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

    /// <summary>
    /// Gets or sets what is called to edit the shape of the selected LED in the view.
    /// </summary>
    [Parameter]
    public EventCallback OnEditShape { get; set; }

    /// <summary>
    /// Gets or sets what is called to slice the shape of the selected LED into LEDs.
    /// </summary>
    [Parameter]
    public EventCallback OnSlice { get; set; }

    // A LED is only shown if there is a view
    private Size Unit => Document.View?.Unit ?? default;

    #endregion

    #region Methods

    private static string? Common(ImmutableArray<LedLayout> leds, Func<LedLayout, string?> value) => PropertyEdits.GetCommon(leds.Select(value));

    private static string LengthLabel(LedLength length)
        => length switch
        {
            LedLength.X => "x",
            LedLength.Y => "y",
            LedLength.Width => "w",
            _ => "h"
        };

    // Only once images are opened, before every image is missing
    private IEnumerable<string> MissingImages(LedLayout led)
        => Images.Count == 0 ? [] : led.Images.Values.Prepend(led.Image).OfType<string>().Where(x => Images.Resolve(x) == null).Distinct(StringComparer.OrdinalIgnoreCase);

    private async Task SetShapeAsync(Shape shape) => await OnChanged.InvokeAsync(PropertyEdits.SetShape(Document, shape));

    private async Task ReplaceAsync() => await OnChanged.InvokeAsync(Document.ReplaceInVariant());

    private async Task RestoreAsync() => await OnChanged.InvokeAsync(Document.RestoreFromBase());

    private async Task DeleteAsync() => await OnChanged.InvokeAsync(Document.Delete());

    #endregion
}
