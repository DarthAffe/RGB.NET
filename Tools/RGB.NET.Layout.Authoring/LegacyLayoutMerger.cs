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
public sealed record LegacyLayoutFile(string Name, DeviceLayout Layout)
{
    /// <summary>
    /// Gets a function that changes the image paths of the converted layout, for example if it is saved to another directory. The paths are kept if <c>null</c>.
    /// </summary>
    public Func<string, string>? MapImage { get; init; }
}

/// <summary>
/// Represents a layout converted by <see cref="LegacyLayoutMerger"/>.
/// </summary>
/// <param name="Name">The file name without the extension.</param>
/// <param name="Layout">The converted layout.</param>
/// <param name="Sources">The names of the files it was converted from, the first one is the base of the variants.</param>
/// <param name="Notes">What was changed or could not be converted.</param>
public sealed record ConvertedLayout(string Name, DeviceLayout Layout, ImmutableArray<string> Sources, ImmutableArray<string> Notes);

/// <summary>
/// Converts files of the deprecated XML format with <see cref="LegacyLayoutConverter"/> and merges the files of the same device for different physical layouts,
/// like "K95-ANSI" and "K95-ISO", into one layout with variants.
/// </summary>
public static class LegacyLayoutMerger
{
    #region Constants

    private static readonly char[] SUFFIX_SEPARATORS = ['-', '_', ' '];

    #endregion

    #region Methods

    /// <summary>
    /// Converts layout files and merges the files of the same device for different physical layouts.
    /// </summary>
    /// <remarks>
    /// Files are merged if their names only differ by a suffix like "-ANSI" or "-ISO" and their devices only differ in name, description, author and image.
    /// A different device image becomes the image of the variant, a file without one is not merged into a layout with one.
    /// The file without a suffix or else the first in the order of <see cref="KeyboardLayoutType"/> is the base, the others become variants.
    /// </remarks>
    /// <param name="files">The files to convert, files with the same name in different directories have to be converted separately.</param>
    /// <returns>The converted layouts.</returns>
    public static ImmutableArray<ConvertedLayout> Merge(IEnumerable<LegacyLayoutFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        ImmutableArray<ConvertedLayout>.Builder result = ImmutableArray.CreateBuilder<ConvertedLayout>();
        foreach (IGrouping<string, (LegacyLayoutFile File, string BaseName, KeyboardLayoutType Type)> group in files.Select(Classify).GroupBy(x => x.BaseName, StringComparer.OrdinalIgnoreCase))
        {
            List<(LegacyLayoutFile File, string BaseName, KeyboardLayoutType Type)> members = [.. group.OrderBy(x => x.Type).ThenBy(x => x.File.Name, StringComparer.Ordinal)];
            if (members.Count == 1)
                result.Add(ConvertFile(members[0].File));
            else
                MergeGroup(members, result);
        }

        return result.ToImmutable();
    }

    private static void MergeGroup(List<(LegacyLayoutFile File, string BaseName, KeyboardLayoutType Type)> members, ImmutableArray<ConvertedLayout>.Builder result)
    {
        (LegacyLayoutFile baseFile, string baseName, _) = members[0];
        List<string> notes = [];
        DeviceLayout baseLayout = Convert(baseFile, notes);

        Dictionary<KeyboardLayoutType, LayoutVariant> variants = [];
        List<string> sources = [baseFile.Name];
        List<string> authors = [];
        AddAuthor(authors, baseLayout.Author);

        foreach ((LegacyLayoutFile file, _, KeyboardLayoutType type) in members.Skip(1))
        {
            List<string> fileNotes = [];
            DeviceLayout layout = Convert(file, fileNotes);

            string? difference = ((type == KeyboardLayoutType.Unknown) || variants.ContainsKey(type))
                                     ? $"there is another file for {(type == KeyboardLayoutType.Unknown ? "the same name" : type)}"
                                     : GetDifference(baseLayout, layout);
            if (difference != null)
            {
                fileNotes.Add($"Not merged into '{baseName}': {difference}.");
                result.Add(new ConvertedLayout(file.Name, layout, [file.Name], [.. fileNotes]));
                continue;
            }

            LayoutVariant variant = GetVariant(baseLayout, layout);
            variants[type] = variant;
            sources.Add(file.Name);
            if (variant.HasImages)
                notes.Add($"The device image of '{file.Name}' is the image of the variant {type}.");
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
        DeviceLayout merged = LegacyLayoutConverter.Copy(baseLayout, baseLayout.Image, baseLayout.Images, baseLayout.CustomData, baseLayout.Leds,
                                                          variants.ToImmutableDictionary(), authors.Count == 0 ? null : string.Join(", ", authors));

        result.Add(new ConvertedLayout(baseName, merged, [.. sources], [.. notes]));
    }

    private static ConvertedLayout ConvertFile(LegacyLayoutFile file)
    {
        List<string> notes = [];
        return new ConvertedLayout(file.Name, Convert(file, notes), [file.Name], [.. notes]);
    }

    // The images are mapped before the files are compared, the same image has the same path then
    private static DeviceLayout Convert(LegacyLayoutFile file, List<string> notes)
    {
        DeviceLayout layout = LegacyLayoutConverter.Convert(file.Layout, notes);
        return file.MapImage == null ? layout : LegacyLayoutConverter.MapImages(layout, file.MapImage);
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

    // Variants can only change LEDs and the images of the device
    private static string? GetDifference(DeviceLayout a, DeviceLayout b)
    {
        if (a.Type != b.Type) return $"the device type differs ({a.Type} and {b.Type})";
        if (!string.Equals(a.Vendor, b.Vendor, StringComparison.Ordinal)) return $"the vendor differs ('{a.Vendor}' and '{b.Vendor}')";
        if (!string.Equals(a.Model, b.Model, StringComparison.Ordinal)) return $"the model differs ('{a.Model}' and '{b.Model}')";
        if (!a.Models.SequenceEqual(b.Models, StringComparer.Ordinal)) return "the other models differ";
        if (a.Width != b.Width) return $"the width differs ({Format(a.Width)} and {Format(b.Width)} mm)";
        if (a.Height != b.Height) return $"the height differs ({Format(a.Height)} and {Format(b.Height)} mm)";
        if ((a.Shape != b.Shape) || !string.Equals(a.ShapeData, b.ShapeData, StringComparison.Ordinal)) return "the shape of the device differs";
        if (!SameDeviceImages(a, b) && (b.Image == null) && b.Images.IsEmpty) return $"the device image differs ('{a.Image}' and none)";
        if (!SameData(a.CustomData, b.CustomData)) return "the custom data of the device differs";

        return null;
    }

    private static LayoutVariant GetVariant(DeviceLayout baseLayout, DeviceLayout layout)
    {
        Dictionary<string, LedLayout> baseLeds = baseLayout.Leds.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        HashSet<string> ids = new(layout.Leds.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);

        // A variant with an image replaces both, the image and the images
        bool hasImages = !SameDeviceImages(baseLayout, layout);
        return new LayoutVariant
        {
            Image = hasImages ? layout.Image : null,
            Images = hasImages ? layout.Images : ImmutableDictionary<string, string>.Empty,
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

    private static bool SameDeviceImages(DeviceLayout a, DeviceLayout b) => string.Equals(a.Image, b.Image, StringComparison.Ordinal) && SameImages(a.Images, b.Images);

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

    private static void AddAuthor(List<string> authors, string? author)
    {
        if (!string.IsNullOrWhiteSpace(author) && !authors.Contains(author, StringComparer.Ordinal))
            authors.Add(author);
    }

    private static string Format(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    #endregion
}
