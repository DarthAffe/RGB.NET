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
    /// Gets the id of the LED.
    /// </summary>
    /// <remarks>
    /// Normally this is the name of a <see cref="LedId"/>.
    /// </remarks>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the <see cref="Core.LedId"/> named by <see cref="Id"/>, ignoring the case.
    /// </summary>
    /// <remarks>
    /// <c>null</c> if it names no known id.
    /// </remarks>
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
    /// Gets the x-position as it is written in the layout file.
    /// </summary>
    /// <remarks>
    /// Examples are "+" and "~2".
    /// <c>null</c> if the layout was not loaded from a file. Saving keeps it as long as it still resolves to <see cref="X"/>.
    /// </remarks>
    public string? DescriptiveX { get; init; }

    /// <summary>
    /// Gets the y-position as it is written in the layout file.
    /// </summary>
    /// <remarks>
    /// Examples are "=" and "+2".
    /// <c>null</c> if the layout was not loaded from a file. Saving keeps it as long as it still resolves to <see cref="Y"/>.
    /// </remarks>
    public string? DescriptiveY { get; init; }

    /// <summary>
    /// Gets the width as it is written in the layout file.
    /// </summary>
    /// <remarks>
    /// Examples are "1.5" (units) and "12mm".
    /// <c>null</c> if the layout was not loaded from a file. Saving keeps it as long as it still resolves to <see cref="Width"/>.
    /// </remarks>
    public string? DescriptiveWidth { get; init; }

    /// <summary>
    /// Gets the height as it is written in the layout file.
    /// </summary>
    /// <remarks>
    /// Examples are "1.5" (units) and "12mm".
    /// <c>null</c> if the layout was not loaded from a file. Saving keeps it as long as it still resolves to <see cref="Height"/>.
    /// </remarks>
    public string? DescriptiveHeight { get; init; }

    /// <summary>
    /// Gets the 'CustomData' element of the LED.
    /// </summary>
    /// <remarks>
    /// It is up to the app to parse it.
    /// It is always saved as 'CustomData', whatever the name of the element is.
    /// </remarks>
    public XElement? CustomData { get; init; }

    #endregion
}
