// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Represents the layout of a <see cref="IRGBDevice"/>.
/// </summary>
/// <remarks>
/// Positions and sizes are resolved, so the layout does not depend on the file format it was loaded from.
/// </remarks>
public sealed class DeviceLayout
{
    #region Constants

    // The size of a standard key
    internal const float DEFAULT_UNIT_SIZE = 19.05f;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the file or source name the <see cref="DeviceLayout"/> was loaded from.
    /// </summary>
    /// <remarks>
    /// Relative paths of images are relative to the directory of this file.
    /// <c>null</c> if the layout was not loaded from a file.
    /// </remarks>
    public string? Source { get; init; }

    /// <summary>
    /// Gets the name of the <see cref="DeviceLayout"/>.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the description of the <see cref="DeviceLayout"/>.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the author of the <see cref="DeviceLayout"/>.
    /// </summary>
    public string? Author { get; init; }

    /// <summary>
    /// Gets the vendor of the device.
    /// </summary>
    public string? Vendor { get; init; }

    /// <summary>
    /// Gets the model of the device.
    /// </summary>
    public string? Model { get; init; }

    /// <summary>
    /// Gets other model names of devices this layout fits.
    /// </summary>
    public ImmutableArray<string> Models
    {
        get;
        init => field = value.IsDefault ? [] : value;
    } = [];

    /// <summary>
    /// Gets the USB ids of the devices this layout fits.
    /// </summary>
    /// <remarks>
    /// They are more specific than the model names, a resolver prefers a layout listing the USB id of the device.
    /// </remarks>
    public ImmutableArray<UsbId> UsbIds
    {
        get;
        init => field = value.IsDefault ? [] : value;
    } = [];

    /// <summary>
    /// Gets the <see cref="RGBDeviceType"/> of the device.
    /// </summary>
    public RGBDeviceType Type { get; init; }

    /// <summary>
    /// Gets the <see cref="Core.Shape"/> of the device.
    /// </summary>
    public Shape Shape { get; init; } = Shape.Rectangle;

    /// <summary>
    /// Gets the vector-data of the shape if <see cref="Shape"/> is <see cref="Shape.Custom"/>.
    /// </summary>
    public string? ShapeData { get; init; }

    /// <summary>
    /// Gets the width of the device in mm.
    /// </summary>
    public float Width { get; init; }

    /// <summary>
    /// Gets the height of the device in mm.
    /// </summary>
    public float Height { get; init; }

    /// <summary>
    /// Gets the size of one unit in mm.
    /// </summary>
    /// <remarks>
    /// By default it is the size of a standard key (19.05mm). It is used to write sizes in units when the layout is saved.
    /// </remarks>
    public Size Unit { get; init; } = new(DEFAULT_UNIT_SIZE, DEFAULT_UNIT_SIZE);

    /// <summary>
    /// Gets the path of the image of the device.
    /// </summary>
    /// <remarks>
    /// A relative path is relative to the directory of the <see cref="Source"/>. A variant can have another one, see <see cref="GetVariant"/>.
    /// </remarks>
    public string? Image { get; init; }

    /// <summary>
    /// Gets images of the device used instead of <see cref="Image"/>, by a name the app chooses.
    /// </summary>
    /// <remarks>
    /// Images for a language use the names of <see cref="IKeyboardDeviceInfo.LogicalLayout"/>.
    /// </remarks>
    public ImmutableDictionary<string, string> Images
    {
        get;
        init => field = value ?? ImmutableDictionary<string, string>.Empty;
    } = ImmutableDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the layouts of the LEDs in the order they are defined.
    /// </summary>
    public ImmutableArray<LedLayout> Leds
    {
        get;
        init => field = value.IsDefault ? [] : value;
    } = [];

    /// <summary>
    /// Gets the changes of the LEDs for keyboards with a specific physical layout.
    /// </summary>
    /// <remarks>
    /// <see cref="GetVariant"/> applies them.
    /// </remarks>
    public ImmutableDictionary<KeyboardLayoutType, LayoutVariant> Variants
    {
        get;
        init => field = value ?? ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty;
    } = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty;

    /// <summary>
    /// Gets the custom data of the layout.
    /// </summary>
    /// <remarks>
    /// It is up to the app to parse it.
    /// It is a <see cref="System.Xml.Linq.XElement"/> for layouts loaded from XML and a <see cref="System.Text.Json.JsonElement"/> for layouts loaded from JSON.
    /// </remarks>
    public object? CustomData { get; init; }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the layout for a keyboard with the specified physical layout.
    /// </summary>
    /// <remarks>
    /// The LEDs of the variant replace the LEDs with the same id and the others are added at the end.
    /// If the variant has an image or images, they replace the image and the images of the layout.
    /// The returned layout has no variants. If there is no variant for <paramref name="layoutType"/> this layout is returned.
    /// </remarks>
    /// <param name="layoutType">The physical layout of the keyboard.</param>
    /// <returns>The layout for the keyboard.</returns>
    public DeviceLayout GetVariant(KeyboardLayoutType layoutType)
    {
        if (!Variants.TryGetValue(layoutType, out LayoutVariant? variant)) return this;

        HashSet<string> removed = new(variant.RemovedLeds, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, LedLayout> replaced = new(StringComparer.OrdinalIgnoreCase);
        foreach (LedLayout led in variant.Leds)
            replaced[led.Id] = led;

        ImmutableArray<LedLayout>.Builder leds = ImmutableArray.CreateBuilder<LedLayout>(Leds.Length + variant.Leds.Length);
        foreach (LedLayout led in Leds)
        {
            if (replaced.Remove(led.Id, out LedLayout? replacement))
                leds.Add(replacement);
            else if (!removed.Contains(led.Id))
                leds.Add(led);
        }

        // The LEDs that replaced nothing are added in the order of the variant
        foreach (LedLayout led in variant.Leds)
            if (replaced.Remove(led.Id, out LedLayout? added))
                leds.Add(added);

        return new DeviceLayout
        {
            Source = Source,
            Name = Name,
            Description = Description,
            Author = Author,
            Vendor = Vendor,
            Model = Model,
            Models = Models,
            UsbIds = UsbIds,
            Type = Type,
            Shape = Shape,
            ShapeData = ShapeData,
            Width = Width,
            Height = Height,
            Unit = Unit,
            Image = variant.HasImages ? variant.Image : Image,
            Images = variant.HasImages ? variant.Images : Images,
            Leds = leds.ToImmutable(),
            CustomData = CustomData
        };
    }

    #endregion
}
