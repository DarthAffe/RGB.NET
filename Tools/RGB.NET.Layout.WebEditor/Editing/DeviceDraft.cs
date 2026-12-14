using System;
using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents the values of a <see cref="DeviceLayout"/> to change, the layout itself cannot be changed.
/// </summary>
public sealed class DeviceDraft
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the file the layout was loaded from.
    /// </summary>
    public string? Source { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the author.
    /// </summary>
    public string? Author { get; set; }

    /// <summary>
    /// Gets or sets the vendor.
    /// </summary>
    public string? Vendor { get; set; }

    /// <summary>
    /// Gets or sets the model.
    /// </summary>
    public string? Model { get; set; }

    /// <summary>
    /// Gets or sets the other models the layout fits.
    /// </summary>
    public ImmutableArray<string> Models { get; set; } = [];

    /// <summary>
    /// Gets or sets the USB ids of the devices the layout fits.
    /// </summary>
    public ImmutableArray<UsbId> UsbIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the device type.
    /// </summary>
    public RGBDeviceType Type { get; set; }

    /// <summary>
    /// Gets or sets the shape.
    /// </summary>
    public Shape Shape { get; set; }

    /// <summary>
    /// Gets or sets the SVG path of a custom shape.
    /// </summary>
    public string? ShapeData { get; set; }

    /// <summary>
    /// Gets or sets the width in mm.
    /// </summary>
    public float Width { get; set; }

    /// <summary>
    /// Gets or sets the height in mm.
    /// </summary>
    public float Height { get; set; }

    /// <summary>
    /// Gets or sets the size of a unit in mm.
    /// </summary>
    public Size Unit { get; set; }

    /// <summary>
    /// Gets or sets the path of the default image.
    /// </summary>
    public string? Image { get; set; }

    /// <summary>
    /// Gets or sets the images by their key.
    /// </summary>
    public ImmutableDictionary<string, string> Images { get; set; } = ImmutableDictionary<string, string>.Empty;

    /// <summary>
    /// Gets or sets the LEDs.
    /// </summary>
    public ImmutableArray<LedLayout> Leds { get; set; } = [];

    /// <summary>
    /// Gets or sets the variants.
    /// </summary>
    public ImmutableDictionary<KeyboardLayoutType, LayoutVariant> Variants { get; set; } = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty;

    /// <summary>
    /// Gets or sets the data for apps.
    /// </summary>
    public object? CustomData { get; set; }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a draft with the values of a layout.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The draft.</returns>
    public static DeviceDraft From(DeviceLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        return new DeviceDraft
        {
            Source = layout.Source,
            Name = layout.Name,
            Description = layout.Description,
            Author = layout.Author,
            Vendor = layout.Vendor,
            Model = layout.Model,
            Models = layout.Models,
            UsbIds = layout.UsbIds,
            Type = layout.Type,
            Shape = layout.Shape,
            ShapeData = layout.ShapeData,
            Width = layout.Width,
            Height = layout.Height,
            Unit = layout.Unit,
            Image = layout.Image,
            Images = layout.Images,
            Leds = layout.Leds,
            Variants = layout.Variants,
            CustomData = layout.CustomData
        };
    }

    /// <summary>
    /// Creates the layout with the values of the draft.
    /// </summary>
    /// <returns>The layout.</returns>
    public DeviceLayout ToLayout()
        => new()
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
            Image = Image,
            Images = Images,
            Leds = Leds,
            Variants = Variants,
            CustomData = CustomData
        };

    #endregion
}
