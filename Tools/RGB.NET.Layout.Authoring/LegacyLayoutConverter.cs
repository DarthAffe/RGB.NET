// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Represents a layout in the deprecated XML format that is converted.
/// </summary>
/// <param name="Name">The file name without the extension, like "K95-ISO".</param>
/// <param name="Layout">The loaded layout.</param>
public sealed record LegacyLayoutFile(string Name, DeviceLayout Layout);

/// <summary>
/// Represents a layout converted by <see cref="LegacyLayoutConverter"/>.
/// </summary>
/// <param name="Name">The file name without the extension.</param>
/// <param name="Layout">The converted layout.</param>
/// <param name="Sources">The names of the files it was converted from, the first one is the base of the variants.</param>
/// <param name="Notes">What was changed or could not be converted.</param>
public sealed record ConvertedLayout(string Name, DeviceLayout Layout, ImmutableArray<string> Sources, ImmutableArray<string> Notes);

/// <summary>
/// Converts layouts of the deprecated XML format, so they can be saved as JSON.
/// </summary>
/// <remarks>
/// The images that were stored as custom data become <see cref="DeviceLayout.Image"/> and <see cref="LedLayout.Image"/>:
/// <list type="bullet">
/// <item>"DeviceImage" in the custom data of the device becomes the image of the device.</item>
/// <item>"LogicalLayouts" with "LogicalLayout"-elements in the custom data of a LED become its images: the one without a name, else the most used one,
/// is the image and the others are the images by their name.</item>
/// </list>
/// Other custom data is kept and saved as JSON data.
/// Files of the same device for different physical layouts, like "K95-ANSI" and "K95-ISO", are merged into one layout with variants.
/// </remarks>
public static class LegacyLayoutConverter
{
    #region Constants

    private const string DEVICE_IMAGE = "DeviceImage";
    private const string LOGICAL_LAYOUTS = "LogicalLayouts";
    private const string LOGICAL_LAYOUT = "LogicalLayout";
    private const string NAME = "Name";
    private const string IMAGE = "Image";

    private static readonly char[] SUFFIX_SEPARATORS = ['-', '_', ' '];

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
    /// Converts layout files and merges the files of the same device for different physical layouts.
    /// </summary>
    /// <remarks>
    /// Files are merged if their names only differ by a suffix like "-ANSI" or "-ISO" and their devices only differ in name, description and author.
    /// The file without a suffix or else the first in the order of <see cref="KeyboardLayoutType"/> is the base, the others become variants.
    /// </remarks>
    /// <param name="files">The files to convert, files with the same name in different directories have to be converted separately.</param>
    /// <returns>The converted layouts.</returns>
    public static ImmutableArray<ConvertedLayout> Convert(IEnumerable<LegacyLayoutFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        ImmutableArray<ConvertedLayout>.Builder result = ImmutableArray.CreateBuilder<ConvertedLayout>();
        foreach (IGrouping<string, (LegacyLayoutFile File, string BaseName, KeyboardLayoutType Type)> group in files.Select(Classify).GroupBy(x => x.BaseName, StringComparer.OrdinalIgnoreCase))
        {
            List<(LegacyLayoutFile File, string BaseName, KeyboardLayoutType Type)> members = [.. group.OrderBy(x => x.Type).ThenBy(x => x.File.Name, StringComparer.Ordinal)];
            if (members.Count == 1)
                result.Add(ConvertFile(members[0].File));
            else
                Merge(members, result);
        }

        return result.ToImmutable();
    }

    private static void Merge(List<(LegacyLayoutFile File, string BaseName, KeyboardLayoutType Type)> members, ImmutableArray<ConvertedLayout>.Builder result)
    {
        (LegacyLayoutFile baseFile, string baseName, _) = members[0];
        List<string> notes = [];
        DeviceLayout baseLayout = Convert(baseFile.Layout, notes);

        Dictionary<KeyboardLayoutType, LayoutVariant> variants = [];
        List<string> sources = [baseFile.Name];
        List<string> authors = [];
        AddAuthor(authors, baseLayout.Author);

        foreach ((LegacyLayoutFile file, _, KeyboardLayoutType type) in members.Skip(1))
        {
            List<string> fileNotes = [];
            DeviceLayout layout = Convert(file.Layout, fileNotes);

            string? difference = ((type == KeyboardLayoutType.Unknown) || variants.ContainsKey(type))
                                     ? $"there is another file for {(type == KeyboardLayoutType.Unknown ? "the same name" : type)}"
                                     : GetDifference(baseLayout, layout);
            if (difference != null)
            {
                fileNotes.Add($"Not merged into '{baseName}': {difference}.");
                result.Add(new ConvertedLayout(file.Name, layout, [file.Name], [.. fileNotes]));
                continue;
            }

            variants[type] = GetVariant(baseLayout, layout);
            sources.Add(file.Name);
            notes.AddRange(fileNotes);
            AddAuthor(authors, layout.Author);

            if (!string.Equals(baseLayout.Name, layout.Name, StringComparison.Ordinal))
                notes.Add($"The name of '{baseFile.Name}' is kept, '{file.Name}' is named '{layout.Name}'.");
            if (!string.Equals(baseLayout.Description, layout.Description, StringComparison.Ordinal))
                notes.Add($"The description of '{baseFile.Name}' is kept, '{file.Name}' has another one.");
        }

        // Nothing merged, the base keeps its name
        if (variants.Count == 0)
        {
            result.Add(new ConvertedLayout(baseFile.Name, baseLayout, [baseFile.Name], [.. notes]));
            return;
        }

        notes.Insert(0, $"Merged {string.Join(", ", sources.Select(x => $"'{x}'"))} with the variants {string.Join(", ", variants.Keys.Order())}.");
        DeviceLayout merged = Copy(baseLayout, baseLayout.Image, baseLayout.CustomData, baseLayout.Leds,
                                   variants.ToImmutableDictionary(), authors.Count == 0 ? null : string.Join(", ", authors));

        result.Add(new ConvertedLayout(baseName, merged, [.. sources], [.. notes]));
    }

    private static ConvertedLayout ConvertFile(LegacyLayoutFile file)
    {
        List<string> notes = [];
        DeviceLayout layout = Convert(file.Layout, notes);
        return new ConvertedLayout(file.Name, layout, [file.Name], [.. notes]);
    }

    // "K95-ISO" is the ISO file of "K95"
    private static (LegacyLayoutFile File, string BaseName, KeyboardLayoutType Type) Classify(LegacyLayoutFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        int separator = file.Name.LastIndexOfAny(SUFFIX_SEPARATORS);
        if (separator > 0)
        {
            string suffix = file.Name[(separator + 1)..];
            KeyboardLayoutType type = Enum.GetValues<KeyboardLayoutType>().FirstOrDefault(x => (x != KeyboardLayoutType.Unknown)
                                                                                             && string.Equals(x.ToString(), suffix, StringComparison.OrdinalIgnoreCase));
            if (type != KeyboardLayoutType.Unknown)
                return (file, file.Name[..separator], type);
        }

        return (file, file.Name, KeyboardLayoutType.Unknown);
    }

    private static DeviceLayout Convert(DeviceLayout layout, List<string> notes)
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
    private static bool TryReadLogicalLayouts(XElement logicalLayouts, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out List<(string? Name, string Image)>? entries)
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

    // Variants can only change LEDs
    private static string? GetDifference(DeviceLayout a, DeviceLayout b)
    {
        if (a.Type != b.Type) return $"the device type differs ({a.Type} and {b.Type})";
        if (!string.Equals(a.Vendor, b.Vendor, StringComparison.Ordinal)) return $"the vendor differs ('{a.Vendor}' and '{b.Vendor}')";
        if (!string.Equals(a.Model, b.Model, StringComparison.Ordinal)) return $"the model differs ('{a.Model}' and '{b.Model}')";
        if (!a.Models.SequenceEqual(b.Models, StringComparer.Ordinal)) return "the other models differ";
        if (a.Width != b.Width) return $"the width differs ({Format(a.Width)} and {Format(b.Width)} mm)";
        if (a.Height != b.Height) return $"the height differs ({Format(a.Height)} and {Format(b.Height)} mm)";
        if ((a.Shape != b.Shape) || !string.Equals(a.ShapeData, b.ShapeData, StringComparison.Ordinal)) return "the shape of the device differs";
        if (!string.Equals(a.Image, b.Image, StringComparison.Ordinal)) return $"the device image differs ('{a.Image}' and '{b.Image}')";
        if (!SameImages(a.Images, b.Images)) return "the device images differ";
        if (!SameData(a.CustomData, b.CustomData)) return "the custom data of the device differs";

        return null;
    }

    private static LayoutVariant GetVariant(DeviceLayout baseLayout, DeviceLayout layout)
    {
        Dictionary<string, LedLayout> baseLeds = baseLayout.Leds.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        HashSet<string> ids = new(layout.Leds.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);

        return new LayoutVariant
        {
            Leds = [.. layout.Leds.Where(x => !baseLeds.TryGetValue(x.Id, out LedLayout? baseLed) || !SameLed(baseLed, x))],
            RemovedLeds = [.. baseLayout.Leds.Where(x => !ids.Contains(x.Id)).Select(x => x.Id)]
        };
    }

    private static bool SameLed(LedLayout a, LedLayout b)
        => string.Equals(a.Id, b.Id, StringComparison.Ordinal)
        && (a.Shape == b.Shape) && string.Equals(a.ShapeData, b.ShapeData, StringComparison.Ordinal)
        && (a.X == b.X) && (a.Y == b.Y) && (a.Width == b.Width) && (a.Height == b.Height)
        && string.Equals(a.Image, b.Image, StringComparison.Ordinal) && SameImages(a.Images, b.Images)
        && SameData(a.CustomData, b.CustomData);

    private static bool SameImages(ImmutableDictionary<string, string> a, ImmutableDictionary<string, string> b)
        => (a.Count == b.Count) && a.All(x => b.TryGetValue(x.Key, out string? image) && string.Equals(x.Value, image, StringComparison.Ordinal));

    private static bool SameData(object? a, object? b)
        => (a, b) switch
        {
            (null, null) => true,
            (XElement x, XElement y) => XNode.DeepEquals(x, y),
            (JsonElement x, JsonElement y) => JsonElement.DeepEquals(x, y),
            _ => false
        };

    private static bool HasAttributes(XElement element) => element.Attributes().Any(x => !x.IsNamespaceDeclaration);

    private static bool IsEmpty(XElement element) => !element.HasElements && !HasAttributes(element) && string.IsNullOrWhiteSpace(element.Value);

    private static void AddAuthor(List<string> authors, string? author)
    {
        if (!string.IsNullOrWhiteSpace(author) && !authors.Contains(author, StringComparer.Ordinal))
            authors.Add(author);
    }

    private static DeviceLayout Copy(DeviceLayout layout, string? image, object? data, ImmutableArray<LedLayout> leds,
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

    private static string Format(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    #endregion
}
