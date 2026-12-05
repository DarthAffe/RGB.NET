using System;
using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents the values of a <see cref="LedLayout"/> to change, the layout itself cannot be changed.
/// </summary>
public sealed class LedDraft
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the id.
    /// </summary>
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the shape.
    /// </summary>
    public Shape Shape { get; set; }

    /// <summary>
    /// Gets or sets the SVG path of a custom shape.
    /// </summary>
    public string? ShapeData { get; set; }

    /// <summary>
    /// Gets or sets the left in mm.
    /// </summary>
    public float X { get; set; }

    /// <summary>
    /// Gets or sets the top in mm.
    /// </summary>
    public float Y { get; set; }

    /// <summary>
    /// Gets or sets the width in mm.
    /// </summary>
    public float Width { get; set; }

    /// <summary>
    /// Gets or sets the height in mm.
    /// </summary>
    public float Height { get; set; }

    /// <summary>
    /// Gets or sets the path of the default image.
    /// </summary>
    public string? Image { get; set; }

    /// <summary>
    /// Gets or sets the images by their key.
    /// </summary>
    public ImmutableDictionary<string, string> Images { get; set; } = ImmutableDictionary<string, string>.Empty;

    /// <summary>
    /// Gets or sets the data for apps.
    /// </summary>
    public object? CustomData { get; set; }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a draft with the values of a LED.
    /// </summary>
    /// <param name="led">The LED.</param>
    /// <returns>The draft.</returns>
    public static LedDraft From(LedLayout led)
    {
        ArgumentNullException.ThrowIfNull(led);

        return new LedDraft
        {
            Id = led.Id,
            Shape = led.Shape,
            ShapeData = led.ShapeData,
            X = led.X,
            Y = led.Y,
            Width = led.Width,
            Height = led.Height,
            Image = led.Image,
            Images = led.Images,
            CustomData = led.CustomData
        };
    }

    /// <summary>
    /// Creates the LED with the values of the draft.
    /// </summary>
    /// <returns>The LED.</returns>
    public LedLayout ToLayout()
        => new()
        {
            Id = Id,
            Shape = Shape,
            ShapeData = ShapeData,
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
