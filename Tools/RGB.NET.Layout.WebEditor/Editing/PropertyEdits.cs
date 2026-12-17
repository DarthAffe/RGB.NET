using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents a length of a LED.
/// </summary>
public enum LedLength
{
    /// <summary>
    /// The left.
    /// </summary>
    X,

    /// <summary>
    /// The top.
    /// </summary>
    Y,

    /// <summary>
    /// The width.
    /// </summary>
    Width,

    /// <summary>
    /// The height.
    /// </summary>
    Height
}

/// <summary>
/// Represents a text of a layout.
/// </summary>
public enum DeviceText
{
    /// <summary>
    /// The name.
    /// </summary>
    Name,

    /// <summary>
    /// The description.
    /// </summary>
    Description,

    /// <summary>
    /// The author.
    /// </summary>
    Author,

    /// <summary>
    /// The vendor.
    /// </summary>
    Vendor,

    /// <summary>
    /// The model.
    /// </summary>
    Model
}

/// <summary>
/// Changes a layout and its selected LEDs by texts typed into the panels.
/// </summary>
public static class PropertyEdits
{
    #region Constants

    private const string LENGTH_HINT = "like 12.5, or in units, like 1.5u";

    // The full box, a path to start from
    private const string DEFAULT_PATH = "M0,0 L1,0 L1,1 L0,1 Z";

    #endregion

    #region Methods

    /// <summary>
    /// Gets the text the selected LEDs share.
    /// </summary>
    /// <param name="values">The text of each selected LED.</param>
    /// <returns>The text, <c>null</c> if the LEDs differ or none is selected.</returns>
    public static string? GetCommon(IEnumerable<string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        string? common = null;
        bool isFirst = true;
        foreach (string? value in values)
        {
            if (isFirst)
            {
                common = value;
                isFirst = false;
            }
            else if (!string.Equals(common, value, StringComparison.Ordinal))
                return null;
        }

        return common;
    }

    /// <summary>
    /// Formats a length of a LED like a layout writes it.
    /// </summary>
    /// <param name="led">The LED.</param>
    /// <param name="length">The length.</param>
    /// <param name="unit">The unit of the layout.</param>
    /// <returns>The text, like "1.5u" or "12.5".</returns>
    public static string Format(LedLayout led, LedLength length, Size unit)
    {
        ArgumentNullException.ThrowIfNull(led);

        return length switch
        {
            LedLength.X => LengthText.Format(led.X, unit.Width),
            LedLength.Y => LengthText.Format(led.Y, unit.Height),
            LedLength.Width => LengthText.Format(led.Width, unit.Width),
            _ => LengthText.Format(led.Height, unit.Height)
        };
    }

    /// <summary>
    /// Sets a length of the selected LEDs.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="length">The length.</param>
    /// <param name="text">The typed length, like "12.5" or "1.5u".</param>
    /// <returns>The reason the length cannot be set, <c>null</c> if it was.</returns>
    public static string? SetLength(LayoutDocument document, LedLength length, string text)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.View is not { } view) return null;

        bool isVertical = length is LedLength.Y or LedLength.Height;
        bool isSize = length is LedLength.Width or LedLength.Height;
        string name = length switch
        {
            LedLength.X => "x",
            LedLength.Y => "y",
            LedLength.Width => "The width",
            _ => "The height"
        };

        if (ParseLength(text, isVertical ? view.Unit.Height : view.Unit.Width, name, isSize, out float value) is { } error) return error;

        return document.ChangeSelection(led =>
        {
            switch (length)
            {
                case LedLength.X:
                    led.X = value;
                    break;
                case LedLength.Y:
                    led.Y = value;
                    break;
                case LedLength.Width:
                    led.Width = value;
                    break;
                default:
                    led.Height = value;
                    break;
            }
        });
    }

    /// <summary>
    /// Sets the shape of the selected LEDs.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="shape">The shape. LEDs that get a <see cref="Shape.Custom"/> shape keep their path or get the full box.</param>
    /// <returns>The reason the shape cannot be set, <c>null</c> if it was.</returns>
    public static string? SetShape(LayoutDocument document, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(document);

        return document.ChangeSelection(led =>
        {
            led.ShapeData = shape == Shape.Custom ? led.ShapeData ?? DEFAULT_PATH : null;
            led.Shape = shape;
        });
    }

    /// <summary>
    /// Sets the path of the selected LEDs, they get a <see cref="Shape.Custom"/> shape.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="text">The SVG path in 0..1 of the LED.</param>
    /// <returns>The reason the path cannot be set, <c>null</c> if it was.</returns>
    public static string? SetPath(LayoutDocument document, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        string path = text.Trim();
        if (!ShapePath.TryParse(path, out _, out string? error)) return error;

        return document.ChangeSelection(led =>
        {
            led.Shape = Shape.Custom;
            led.ShapeData = path;
        });
    }

    /// <summary>
    /// Sets an image of the selected LEDs.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="imageSet">The key of the image, like "DE". <c>null</c> for the default image.</param>
    /// <param name="text">The path of the image, empty to remove it.</param>
    /// <returns>The reason the image cannot be set, <c>null</c> if it was.</returns>
    public static string? SetImage(LayoutDocument document, string? imageSet, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        string? path = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        return document.ChangeSelection(led =>
        {
            if (imageSet == null)
                led.Image = path;
            else
                led.Images = path == null ? led.Images.Remove(imageSet) : led.Images.SetItem(imageSet, path);
        });
    }

    /// <summary>
    /// Sets a text of the layout.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="field">The text.</param>
    /// <param name="text">The new text, empty to remove it.</param>
    /// <returns>The reason the text cannot be set, <c>null</c> if it was.</returns>
    public static string? SetText(LayoutDocument document, DeviceText field, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        string? value = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        return document.ChangeDevice(device =>
        {
            switch (field)
            {
                case DeviceText.Name:
                    device.Name = value;
                    break;
                case DeviceText.Description:
                    device.Description = value;
                    break;
                case DeviceText.Author:
                    device.Author = value;
                    break;
                case DeviceText.Vendor:
                    device.Vendor = value;
                    break;
                default:
                    device.Model = value;
                    break;
            }
        });
    }

    /// <summary>
    /// Sets the device type of the layout.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="text">The name of the type, or the names of the types of a combined device separated by commas.</param>
    /// <returns>The reason the type cannot be set, <c>null</c> if it was.</returns>
    public static string? SetType(LayoutDocument document, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        // Only names, a number is no type
        string[] names = [.. Enum.GetNames<RGBDeviceType>().Where(x => (x != nameof(RGBDeviceType.None)) && (x != nameof(RGBDeviceType.All)))];

        RGBDeviceType type = RGBDeviceType.None;
        foreach (string name in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string? match = names.FirstOrDefault(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                // A third of the letters can be wrong
                string? suggestion = names.Where(x => Distance(x, name) <= Math.Max(1, name.Length / 3)).MinBy(x => Distance(x, name));
                return $"'{name}' is no device type.{(suggestion == null ? null : $" Did you mean '{suggestion}'?")}";
            }

            type |= Enum.Parse<RGBDeviceType>(match);
        }

        return document.ChangeDevice(device => device.Type = type);
    }

    /// <summary>
    /// Sets the other models the layout fits.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="text">The models separated by commas.</param>
    /// <returns>The reason the models cannot be set, <c>null</c> if they were.</returns>
    public static string? SetModels(LayoutDocument document, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        ImmutableArray<string> models = [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];
        return document.ChangeDevice(device => device.Models = models);
    }

    /// <summary>
    /// Sets the USB ids of the devices the layout fits.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="text">The USB ids like 1532:0257, separated by commas or spaces.</param>
    /// <returns>The reason the USB ids cannot be set, <c>null</c> if they were.</returns>
    public static string? SetUsbIds(LayoutDocument document, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        List<UsbId> usbIds = [];
        foreach (string value in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!UsbId.TryParse(value, out UsbId usbId))
                return $"'{value}' is no USB id. Use the vendor and product id with 4 hex digits each, like 1532:0257.";

            if (!usbIds.Contains(usbId))
                usbIds.Add(usbId);
        }

        return document.ChangeDevice(device => device.UsbIds = [.. usbIds]);
    }

    /// <summary>
    /// Sets the width or the height of the layout.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="isHeight"><c>true</c> for the height, <c>false</c> for the width.</param>
    /// <param name="text">The typed length, like "440" or "23u". Empty for no size.</param>
    /// <returns>The reason the size cannot be set, <c>null</c> if it was.</returns>
    public static string? SetSize(LayoutDocument document, bool isHeight, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        if (document.Layout is not { } layout) return null;

        float value = 0;
        if (!string.IsNullOrWhiteSpace(text)
         && (ParseLength(text, isHeight ? layout.Unit.Height : layout.Unit.Width, isHeight ? "The height" : "The width", true, out value) is { } error))
            return error;

        return document.ChangeDevice(device =>
        {
            if (isHeight)
                device.Height = value;
            else
                device.Width = value;
        });
    }

    /// <summary>
    /// Sets the unit of the layout. The LEDs stay where they are, only lengths that are written in units change.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="text">The size of a unit in mm, like "19.05", or its width and height, like "19.05 × 17".</param>
    /// <returns>The reason the unit cannot be set, <c>null</c> if it was.</returns>
    public static string? SetUnit(LayoutDocument document, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        string[] parts = text.Split(['×', 'x', 'X', '*', ',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        float[] values = new float[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!float.TryParse(parts[i].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out values[i]) || !(values[i] > 0) || !float.IsFinite(values[i]))
                return "The unit has to be its size in mm, like 19.05, or its width and height, like 19.05 × 17.";

        Size unit = values.Length switch
        {
            1 => new Size(values[0], values[0]),
            2 => new Size(values[0], values[1]),
            _ => default
        };
        if (unit == default) return "The unit has to be its size in mm, like 19.05, or its width and height, like 19.05 × 17.";

        return document.ChangeDevice(device => device.Unit = unit);
    }

    /// <summary>
    /// Sets the image of the layout.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="imageSet">The key of the image, like "White". <c>null</c> for the default image.</param>
    /// <param name="text">The path of the image, empty to remove it.</param>
    /// <returns>The reason the image cannot be set, <c>null</c> if it was.</returns>
    public static string? SetDeviceImage(LayoutDocument document, string? imageSet, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        string? path = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        return document.ChangeDevice(device =>
        {
            if (imageSet == null)
                device.Image = path;
            else
                device.Images = path == null ? device.Images.Remove(imageSet) : device.Images.SetItem(imageSet, path);
        });
    }

    /// <summary>
    /// Sets the image of the device for the shown variant.
    /// </summary>
    /// <remarks>
    /// The image and images of a variant replace the ones of the layout. A variant left without images, LEDs and removed LEDs is deleted.
    /// </remarks>
    /// <param name="document">The layout.</param>
    /// <param name="imageSet">The key of the image, like "White". <c>null</c> for the default image.</param>
    /// <param name="text">The path of the image, empty to remove it.</param>
    /// <returns>The reason the image cannot be set, <c>null</c> if it was.</returns>
    public static string? SetVariantImage(LayoutDocument document, string? imageSet, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        KeyboardLayoutType type = document.Variant;
        if ((document.Layout is not { } layout) || !layout.Variants.TryGetValue(type, out LayoutVariant? variant)) return "Show a variant to set its image.";

        string? path = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        LayoutVariant changed = new()
        {
            Image = imageSet == null ? path : variant.Image,
            Images = imageSet == null ? variant.Images : path == null ? variant.Images.Remove(imageSet) : variant.Images.SetItem(imageSet, path),
            Leds = variant.Leds,
            RemovedLeds = variant.RemovedLeds
        };

        bool isEmpty = !changed.HasImages && changed.Leds.IsEmpty && changed.RemovedLeds.IsEmpty;
        return document.ChangeDevice(device => device.Variants = isEmpty ? device.Variants.Remove(type) : device.Variants.SetItem(type, changed));
    }

    /// <summary>
    /// Sets the outline of the device.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="shape">The shape. A device that gets a <see cref="Shape.Custom"/> shape keeps its path or gets the full box.</param>
    /// <returns>The reason the outline cannot be set, <c>null</c> if it was.</returns>
    public static string? SetDeviceShape(LayoutDocument document, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(document);

        return document.ChangeDevice(device =>
        {
            device.ShapeData = shape == Shape.Custom ? device.ShapeData ?? DEFAULT_PATH : null;
            device.Shape = shape;
        });
    }

    /// <summary>
    /// Sets the path of the outline of the device, it gets a <see cref="Shape.Custom"/> shape.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="text">The SVG path in 0..1 of the device.</param>
    /// <returns>The reason the path cannot be set, <c>null</c> if it was.</returns>
    public static string? SetDevicePath(LayoutDocument document, string text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);

        string path = text.Trim();
        if (!ShapePath.TryParse(path, out _, out string? error)) return error;

        return document.ChangeDevice(device =>
        {
            device.Shape = Shape.Custom;
            device.ShapeData = path;
        });
    }

    private static string? ParseLength(string text, float unit, string name, bool isSize, out float value)
    {
        if (!LengthText.TryParse(text, unit, out value))
            return $"{(name.Length == 1 ? $"'{name}'" : name)} has to be a length in mm, {LENGTH_HINT}.";

        return isSize && (value < 0) ? $"{name} cannot be negative." : null;
    }

    // The number of letters to change to get from one name to the other
    private static int Distance(string a, string b)
    {
        a = a.ToLowerInvariant();
        b = b.ToLowerInvariant();

        int[] previous = [.. Enumerable.Range(0, b.Length + 1)];
        int[] current = new int[b.Length + 1];
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1], previous[j]) + 1, previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    #endregion
}
