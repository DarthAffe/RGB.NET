// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Xml.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Represents the layout of a <see cref="Led"/>.
/// </summary>
public sealed class LedLayout
{
    #region Properties & Fields

    /// <summary>
    /// Gets the id of the LED. Normally this is the name of a <see cref="LedId"/>.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the <see cref="Core.LedId"/> named by <see cref="Id"/>, ignoring the case. <c>null</c> if it names no known id.
    /// </summary>
    public LedId? LedId => LedIdNames.TryGet(Id, out LedId id) ? id : null;

    /// <summary>
    /// Gets the <see cref="Core.Shape"/> of the LED.
    /// </summary>
    public Shape Shape { get; init; } = Shape.Rectangle;

    /// <summary>
    /// Gets the vector-data of the shape if <see cref="Shape"/> is <see cref="Shape.Custom"/>.
    /// </summary>
    public string? ShapeData { get; init; }

    /// <summary>
    /// Gets the x-position of the LED relative to the device in mm.
    /// </summary>
    public float X { get; init; }

    /// <summary>
    /// Gets the y-position of the LED relative to the device in mm.
    /// </summary>
    public float Y { get; init; }

    /// <summary>
    /// Gets the width of the LED in mm.
    /// </summary>
    public float Width { get; init; }

    /// <summary>
    /// Gets the height of the LED in mm.
    /// </summary>
    public float Height { get; init; }

    /// <summary>
    /// Gets the x-position as it is written in the layout file, for example "+" or "~2".
    /// <c>null</c> if the layout was not loaded from a file. Saving keeps it as long as it still resolves to <see cref="X"/>.
    /// </summary>
    public string? DescriptiveX { get; init; }

    /// <summary>
    /// Gets the y-position as it is written in the layout file, for example "=" or "+2".
    /// <c>null</c> if the layout was not loaded from a file. Saving keeps it as long as it still resolves to <see cref="Y"/>.
    /// </summary>
    public string? DescriptiveY { get; init; }

    /// <summary>
    /// Gets the width as it is written in the layout file, for example "1.5" (units) or "12mm".
    /// <c>null</c> if the layout was not loaded from a file. Saving keeps it as long as it still resolves to <see cref="Width"/>.
    /// </summary>
    public string? DescriptiveWidth { get; init; }

    /// <summary>
    /// Gets the height as it is written in the layout file, for example "1.5" (units) or "12mm".
    /// <c>null</c> if the layout was not loaded from a file. Saving keeps it as long as it still resolves to <see cref="Height"/>.
    /// </summary>
    public string? DescriptiveHeight { get; init; }

    /// <summary>
    /// Gets the 'CustomData' element of the LED. It is up to the app to parse it.
    /// It is always saved as 'CustomData', whatever the name of the element is.
    /// </summary>
    public XElement? CustomData { get; init; }

    #endregion
}
