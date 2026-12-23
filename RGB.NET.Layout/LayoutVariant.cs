// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Represents the changes of a <see cref="DeviceLayout"/> for keyboards with a specific <see cref="KeyboardLayoutType"/>.
/// </summary>
/// <remarks>
/// Changed copies are created using <c>with</c>. Collections are not compared by their content.
/// </remarks>
public sealed record LayoutVariant
{
    #region Properties & Fields

    /// <summary>
    /// Gets the path of the image of the device for this physical layout.
    /// </summary>
    /// <remarks>
    /// If the variant has an image or images, they replace both <see cref="DeviceLayout.Image"/> and <see cref="DeviceLayout.Images"/>.
    /// A relative path is relative to the directory of the <see cref="DeviceLayout.Source"/>.
    /// </remarks>
    public string? Image { get; init; }

    /// <summary>
    /// Gets images of the device for this physical layout used instead of <see cref="Image"/>, by a name the app chooses.
    /// </summary>
    /// <remarks>
    /// If the variant has an image or images, they replace both <see cref="DeviceLayout.Image"/> and <see cref="DeviceLayout.Images"/>.
    /// Images for a language use the names of <see cref="IKeyboardDeviceInfo.LogicalLayout"/>.
    /// </remarks>
    public ImmutableDictionary<string, string> Images
    {
        get;
        init => field = value ?? ImmutableDictionary<string, string>.Empty;
    } = ImmutableDictionary<string, string>.Empty;

    /// <summary>
    /// Gets a value indicating whether the variant replaces the images of the device.
    /// </summary>
    public bool HasImages => (Image != null) || !Images.IsEmpty;

    /// <summary>
    /// Gets the LEDs replacing the LEDs of the layout with the same id or added to it.
    /// </summary>
    public ImmutableArray<LedLayout> Leds
    {
        get;
        init => field = value.IsDefault ? [] : value;
    } = [];

    /// <summary>
    /// Gets the ids of the LEDs removed from the layout.
    /// </summary>
    public ImmutableArray<string> RemovedLeds
    {
        get;
        init => field = value.IsDefault ? [] : value;
    } = [];

    #endregion
}
