// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Xml.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Converts the custom data of layouts in the deprecated XML format, so they can be saved as JSON.
/// </summary>
/// <remarks>
/// The images that were stored as custom data become <see cref="DeviceLayout.Image"/> and <see cref="LedLayout.Image"/>:
/// <list type="bullet">
/// <item>"DeviceImage" in the custom data of the device becomes the image of the device.</item>
/// <item>"LogicalLayouts" with "LogicalLayout"-elements in the custom data of a LED become its images: the one without a name, else the most used one,
/// is the image and the others are the images by their name.</item>
/// </list>
/// Other custom data is kept and saved as JSON data. A LED defined more than once keeps its last definition, the one that was applied.
/// Layouts without such custom data, like JSON layouts, keep their images.
/// </remarks>
public static class LegacyLayoutConverter
{
    #region Constants

    private const string DEVICE_IMAGE = "DeviceImage";
    private const string LOGICAL_LAYOUTS = "LogicalLayouts";
    private const string LOGICAL_LAYOUT = "LogicalLayout";
    private const string NAME = "Name";
    private const string IMAGE = "Image";

    #endregion

    #region Methods

    /// <summary>
    /// Converts the custom data of a layout.
    /// </summary>
    /// <param name="layout">The layout to convert.</param>
    /// <returns>The converted layout.</returns>
    public static DeviceLayout Convert(DeviceLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        return Convert(layout, []);
    }

    /// <summary>
    /// Converts the custom data of a layout and tells what was changed.
    /// </summary>
    /// <param name="layout">The layout to convert.</param>
    /// <param name="notes">The list the notes about LEDs defined more than once are added to.</param>
    /// <returns>The converted layout.</returns>
    internal static DeviceLayout Convert(DeviceLayout layout, List<string> notes)
    {
        (string? image, object? data) = ConvertDeviceData(layout.Image, layout.CustomData);

        // Saving needs every id once, the last definition is the one that is applied
        List<LedLayout> leds = [];
        List<string> duplicates = [];
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        for (int i = layout.Leds.Length - 1; i >= 0; i--)
        {
            LedLayout led = layout.Leds[i];
            if (ids.Add(led.Id))
                leds.Add(ConvertLed(led));
            else
                duplicates.Add($"The LED '{led.Id}' is defined more than once, the last definition is kept.");
        }

        leds.Reverse();
        duplicates.Reverse();
        notes.AddRange(duplicates);

        ImmutableDictionary<KeyboardLayoutType, LayoutVariant> variants = layout.Variants.ToImmutableDictionary(
            x => x.Key, x => new LayoutVariant { Leds = [.. x.Value.Leds.Select(ConvertLed)], RemovedLeds = x.Value.RemovedLeds });

        return Copy(layout, image, data, [.. leds], variants, layout.Author);
    }

    private static (string? Image, object? Data) ConvertDeviceData(string? image, object? data)
    {
        if ((image != null) || (data is not XElement element)) return (image, data);

        XElement? deviceImage = element.Element(DEVICE_IMAGE);
        if ((deviceImage == null) || deviceImage.HasElements || HasAttributes(deviceImage)) return (image, data);

        // An empty image is no image
        XElement copy = new(element);
        copy.Element(DEVICE_IMAGE)!.Remove();
        return (string.IsNullOrWhiteSpace(deviceImage.Value) ? null : deviceImage.Value.Trim(), IsEmpty(copy) ? null : copy);
    }

    private static LedLayout ConvertLed(LedLayout led)
    {
        if ((led.Image != null) || !led.Images.IsEmpty || (led.CustomData is not XElement element)) return led;

        XElement? logicalLayouts = element.Element(LOGICAL_LAYOUTS);
        if ((logicalLayouts == null) || !TryReadLogicalLayouts(logicalLayouts, out List<(string? Name, string Image)>? entries)) return led;

        // The image without a name is the default, else the one most names use
        string? image = entries.Where(x => x.Name == null).Select(x => x.Image).FirstOrDefault()
                     ?? entries.GroupBy(x => x.Image, StringComparer.Ordinal).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault();

        // The first entry of a name is the one that was used
        ImmutableDictionary<string, string>.Builder images = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach ((string? name, string entryImage) in entries)
            if ((name != null) && names.Add(name) && !string.Equals(entryImage, image, StringComparison.Ordinal))
                images.Add(name, entryImage);

        XElement copy = new(element);
        copy.Element(LOGICAL_LAYOUTS)!.Remove();

        return new LedLayout
        {
            Id = led.Id,
            Shape = led.Shape,
            ShapeData = led.ShapeData,
            X = led.X,
            Y = led.Y,
            Width = led.Width,
            Height = led.Height,
            Image = image,
            Images = images.ToImmutable(),
            CustomData = IsEmpty(copy) ? null : copy
        };
    }

    // Only plain entries are converted, anything else stays custom data. Entries without an image show none, so they are left out.
    private static bool TryReadLogicalLayouts(XElement logicalLayouts, [NotNullWhen(true)] out List<(string? Name, string Image)>? entries)
    {
        entries = null;
        if (HasAttributes(logicalLayouts) || !string.IsNullOrWhiteSpace(string.Concat(logicalLayouts.Nodes().OfType<XText>().Select(x => x.Value)))) return false;

        List<(string? Name, string Image)> result = [];
        foreach (XElement entry in logicalLayouts.Elements())
        {
            if ((entry.Name != LOGICAL_LAYOUT) || entry.HasElements || !string.IsNullOrWhiteSpace(entry.Value)) return false;
            if (entry.Attributes().Any(x => !x.IsNamespaceDeclaration && (x.Name != NAME) && (x.Name != IMAGE))) return false;

            string? image = entry.Attribute(IMAGE)?.Value.Trim();
            if (string.IsNullOrEmpty(image)) continue;

            string? name = entry.Attribute(NAME)?.Value.Trim();
            result.Add((string.IsNullOrEmpty(name) ? null : name, image));
        }

        entries = result;
        return true;
    }

    private static bool HasAttributes(XElement element) => element.Attributes().Any(x => !x.IsNamespaceDeclaration);

    private static bool IsEmpty(XElement element) => !element.HasElements && !HasAttributes(element) && string.IsNullOrWhiteSpace(element.Value);

    /// <summary>
    /// Copies a layout with other images, custom data, LEDs, variants and author.
    /// </summary>
    internal static DeviceLayout Copy(DeviceLayout layout, string? image, object? data, ImmutableArray<LedLayout> leds,
                                      ImmutableDictionary<KeyboardLayoutType, LayoutVariant> variants, string? author)
        => new()
        {
            Source = layout.Source,
            Name = layout.Name,
            Description = layout.Description,
            Author = author,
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
            Image = image,
            Images = layout.Images,
            Leds = leds,
            Variants = variants,
            CustomData = data
        };

    #endregion
}
