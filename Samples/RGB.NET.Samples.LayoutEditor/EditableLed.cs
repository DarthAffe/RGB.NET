using System.Xml.Linq;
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

    // kept as loaded, the serializer only writes them as long as they still give the same values
    public string? DescriptiveX { get; init; }
    public string? DescriptiveY { get; init; }
    public string? DescriptiveWidth { get; init; }
    public string? DescriptiveHeight { get; init; }
    public XElement? CustomData { get; init; }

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
            DescriptiveX = layout.DescriptiveX,
            DescriptiveY = layout.DescriptiveY,
            DescriptiveWidth = layout.DescriptiveWidth,
            DescriptiveHeight = layout.DescriptiveHeight,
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
            DescriptiveX = DescriptiveX,
            DescriptiveY = DescriptiveY,
            DescriptiveWidth = DescriptiveWidth,
            DescriptiveHeight = DescriptiveHeight,
            CustomData = CustomData
        };

    #endregion
}
