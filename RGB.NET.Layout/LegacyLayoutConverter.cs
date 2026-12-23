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
/// <item>"LogicalLayouts" with "LogicalLayout"-elements in the custom data of a LED become its images. The image of the entry without a name is the image of the LED,
/// else the one of the name most LEDs of the layout have, the first of them if several have as many, so the whole layout shows the same logical layout.
/// A LED without either gets its most used image. The images of the other names become the images by their name.</item>
/// </list>
/// An empty image is no image. If it is the image of the LED, the LED has none. An empty image of another name cannot be saved, that name shows the image of the LED.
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
    /// <param name="notes">The list the notes about LEDs defined more than once and empty images that are left out are added to.</param>
    /// <returns>The converted layout.</returns>
    internal static DeviceLayout Convert(DeviceLayout layout, List<string> notes)
    {
        (string? image, object? data) = ConvertDeviceData(layout.Image, layout.CustomData);
        string? defaultName = GetDefaultName(layout.Leds.Concat(layout.Variants.Values.SelectMany(x => x.Leds)));
        LeftOutImages leftOut = new();

        // Saving needs every id once, the last definition is the one that is applied
        List<LedLayout> leds = [];
        List<string> duplicates = [];
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        for (int i = layout.Leds.Length - 1; i >= 0; i--)
        {
            LedLayout led = layout.Leds[i];
            if (ids.Add(led.Id))
                leds.Add(ConvertLed(led, defaultName, leftOut));
            else
                duplicates.Add($"The LED '{led.Id}' is defined more than once, the last definition is kept.");
        }

        leds.Reverse();
        duplicates.Reverse();

        ImmutableDictionary<KeyboardLayoutType, LayoutVariant> variants = layout.Variants.ToImmutableDictionary(
            x => x.Key, x => new LayoutVariant
            {
                Image = x.Value.Image,
                Images = x.Value.Images,
                Leds = [.. x.Value.Leds.Select(led => ConvertLed(led, defaultName, leftOut))],
                RemovedLeds = x.Value.RemovedLeds
            });

        notes.AddRange(duplicates);
        foreach (string name in leftOut.Names)
            notes.Add($"The empty image of '{name}' on {leftOut.Counts[name]} LEDs cannot be saved, '{name}' shows the image of these LEDs instead.");

        return Copy(layout, image, layout.Images, data, [.. leds], variants, layout.Author);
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

    // The name most LEDs have, the first of them if several have as many
    private static string? GetDefaultName(IEnumerable<LedLayout> leds)
    {
        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        List<string> order = [];
        foreach (LedLayout led in leds)
        {
            if (!TryGetLogicalLayouts(led, out _, out List<(string? Name, string? Image)>? entries)) continue;

            foreach (string name in entries.Select(x => x.Name).OfType<string>().Distinct(StringComparer.Ordinal))
                if (counts.TryGetValue(name, out int count))
                    counts[name] = count + 1;
                else
                {
                    counts[name] = 1;
                    order.Add(name);
                }
        }

        // OrderBy is stable, so the first one wins a tie
        return order.OrderByDescending(x => counts[x]).FirstOrDefault();
    }

    private static LedLayout ConvertLed(LedLayout led, string? defaultName, LeftOutImages leftOut)
    {
        if (!TryGetLogicalLayouts(led, out XElement? element, out List<(string? Name, string? Image)>? entries)) return led;

        // The entry without a name, else the one of the default name, else the most used image
        if (!TryGetImage(entries, null, out string? image) && ((defaultName == null) || !TryGetImage(entries, defaultName, out image)))
            image = entries.Select(x => x.Image).OfType<string>().GroupBy(x => x, StringComparer.Ordinal).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault();

        // The first entry of a name is the one that was used
        ImmutableDictionary<string, string>.Builder images = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach ((string? name, string? entryImage) in entries)
        {
            if ((name == null) || !names.Add(name) || string.Equals(entryImage, image, StringComparison.Ordinal)) continue;

            // No image can't be saved for a name, it falls back to the image of the LED
            if (entryImage == null)
                leftOut.Add(name);
            else
                images.Add(name, entryImage);
        }

        XElement copy = new(element);
        copy.Element(LOGICAL_LAYOUTS)!.Remove();

        return Copy(led, image, images.ToImmutable(), IsEmpty(copy) ? null : copy);
    }

    private static bool TryGetLogicalLayouts(LedLayout led, [NotNullWhen(true)] out XElement? element, [NotNullWhen(true)] out List<(string? Name, string? Image)>? entries)
    {
        element = led.CustomData as XElement;
        entries = null;
        if ((led.Image != null) || !led.Images.IsEmpty || (element == null)) return false;

        XElement? logicalLayouts = element.Element(LOGICAL_LAYOUTS);
        return (logicalLayouts != null) && TryReadLogicalLayouts(logicalLayouts, out entries);
    }

    private static bool TryGetImage(List<(string? Name, string? Image)> entries, string? name, out string? image)
    {
        foreach ((string? entryName, string? entryImage) in entries)
            if (string.Equals(entryName, name, StringComparison.Ordinal))
            {
                image = entryImage;
                return true;
            }

        image = null;
        return false;
    }

    // Only plain entries are converted, anything else stays custom data. An empty image is null, the entry shows none.
    private static bool TryReadLogicalLayouts(XElement logicalLayouts, [NotNullWhen(true)] out List<(string? Name, string? Image)>? entries)
    {
        entries = null;
        if (HasAttributes(logicalLayouts) || !string.IsNullOrWhiteSpace(string.Concat(logicalLayouts.Nodes().OfType<XText>().Select(x => x.Value)))) return false;

        List<(string? Name, string? Image)> result = [];
        foreach (XElement entry in logicalLayouts.Elements())
        {
            if ((entry.Name != LOGICAL_LAYOUT) || entry.HasElements || !string.IsNullOrWhiteSpace(entry.Value)) return false;
            if (entry.Attributes().Any(x => !x.IsNamespaceDeclaration && (x.Name != NAME) && (x.Name != IMAGE))) return false;

            string? image = entry.Attribute(IMAGE)?.Value.Trim();
            string? name = entry.Attribute(NAME)?.Value.Trim();
            result.Add((string.IsNullOrEmpty(name) ? null : name, string.IsNullOrEmpty(image) ? null : image));
        }

        entries = result;
        return true;
    }

    private static bool HasAttributes(XElement element) => element.Attributes().Any(x => !x.IsNamespaceDeclaration);

    private static bool IsEmpty(XElement element) => !element.HasElements && !HasAttributes(element) && string.IsNullOrWhiteSpace(element.Value);

    /// <summary>
    /// Copies a layout with changed image paths.
    /// </summary>
    internal static DeviceLayout MapImages(DeviceLayout layout, Func<string, string> map)
    {
        ImmutableDictionary<KeyboardLayoutType, LayoutVariant> variants = layout.Variants.ToImmutableDictionary(
            x => x.Key, x => new LayoutVariant { Image = MapImage(x.Value.Image), Images = MapAll(x.Value.Images), Leds = MapLeds(x.Value.Leds), RemovedLeds = x.Value.RemovedLeds });

        return Copy(layout, MapImage(layout.Image), MapAll(layout.Images), layout.CustomData, MapLeds(layout.Leds), variants, layout.Author);

        string? MapImage(string? image) => image == null ? null : map(image);

        ImmutableDictionary<string, string> MapAll(ImmutableDictionary<string, string> images) => images.ToImmutableDictionary(x => x.Key, x => map(x.Value), images.KeyComparer);

        ImmutableArray<LedLayout> MapLeds(ImmutableArray<LedLayout> leds)
            => [.. leds.Select(x => ((x.Image == null) && x.Images.IsEmpty) ? x : Copy(x, MapImage(x.Image), MapAll(x.Images), x.CustomData))];
    }

    private static LedLayout Copy(LedLayout led, string? image, ImmutableDictionary<string, string> images, object? data)
        => new()
        {
            Id = led.Id,
            Shape = led.Shape,
            ShapeData = led.ShapeData,
            X = led.X,
            Y = led.Y,
            Width = led.Width,
            Height = led.Height,
            Image = image,
            Images = images,
            CustomData = data
        };

    /// <summary>
    /// Copies a layout with other images, custom data, LEDs, variants and author.
    /// </summary>
    internal static DeviceLayout Copy(DeviceLayout layout, string? image, ImmutableDictionary<string, string> images, object? data, ImmutableArray<LedLayout> leds,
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
            Images = images,
            Leds = leds,
            Variants = variants,
            CustomData = data
        };

    #endregion

    // The names whose empty image was left out, in the order they were found
    private sealed class LeftOutImages
    {
        public List<string> Names { get; } = [];
        public Dictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);

        public void Add(string name)
        {
            if (Counts.TryGetValue(name, out int count))
                Counts[name] = count + 1;
            else
            {
                Counts[name] = 1;
                Names.Add(name);
            }
        }
    }
}
