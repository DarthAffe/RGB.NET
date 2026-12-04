using System.Collections.Immutable;
using RGB.NET.Core;
using RGB.NET.Layout;

namespace RGB.NET.Samples.LayoutEditor;

/// <summary>
/// Represents a LED of the edited layout. <see cref="LedLayout"/> cannot be changed, so the editor works on this and creates the layout on save.
/// </summary>
internal sealed class EditableLed
{
    #region Properties & Fields

    public string Id { get; set; } = string.Empty;
    public Shape Shape { get; set; } = Shape.Rectangle;
    public string? ShapeData { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }

    // Kept as loaded, the editor does not change them
    public string? Image { get; init; }
    public ImmutableDictionary<string, string> Images { get; init; } = ImmutableDictionary<string, string>.Empty;
    public object? CustomData { get; init; }

    #endregion

    #region Methods

    public static EditableLed FromLayout(LedLayout layout)
        => new()
        {
            Id = layout.Id,
            Shape = layout.Shape,
            ShapeData = layout.ShapeData,
            X = layout.X,
            Y = layout.Y,
            Width = layout.Width,
            Height = layout.Height,
            Image = layout.Image,
            Images = layout.Images,
            CustomData = layout.CustomData
        };

    public LedLayout ToLayout()
        => new()
        {
            Id = Id,
            Shape = Shape,
            ShapeData = Shape == Shape.Custom ? ShapeData : null,
            X = X,
            Y = Y,
            Width = Width,
            Height = Height,
            Image = Image,
            Images = Images,
            CustomData = CustomData
        };

    #endregion
}
