// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Represents the layout of a <see cref="Led"/>.
/// </summary>
/// <remarks>
/// Changed copies are created using <c>with</c>. Collections and custom data are not compared by their content.
/// </remarks>
public sealed record LedLayout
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
    /// Gets the path of the image of the LED.
    /// </summary>
    /// <remarks>
    /// A relative path is relative to the directory of the <see cref="DeviceLayout.Source"/>.
    /// </remarks>
    public string? Image { get; init; }

    /// <summary>
    /// Gets images of the LED used instead of <see cref="Image"/>, by a name the app chooses.
    /// </summary>
    /// <remarks>
    /// An example are the legends of a key in different languages.
    /// Images for a language use the names of <see cref="IKeyboardDeviceInfo.LogicalLayout"/>.
    /// </remarks>
    public ImmutableDictionary<string, string> Images
    {
        get;
        init => field = value ?? ImmutableDictionary<string, string>.Empty;
    } = ImmutableDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the custom data of the LED.
    /// </summary>
    /// <remarks>
    /// It is up to the app to parse it.
    /// It is a <see cref="System.Xml.Linq.XElement"/> for layouts loaded from XML and a <see cref="System.Text.Json.JsonElement"/> for layouts loaded from JSON.
    /// </remarks>
    public object? CustomData { get; init; }

    #endregion
}
