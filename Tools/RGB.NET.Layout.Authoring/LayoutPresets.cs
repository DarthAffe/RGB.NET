// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Provides the layouts to start with: keyboards, a mouse, a LED strip, a fan, a LED matrix and a generic device.
/// </summary>
/// <remarks>
/// The presets use rows and generators with comments, they are examples of the layout format as well.
/// </remarks>
public static class LayoutPresets
{
    #region Constants

    // The order they are listed in
    private static readonly string[] NAMES = ["keyboard", "keyboard-tkl", "keyboard-60", "mouse", "strip", "fan", "matrix", "generic"];

    #endregion

    #region Properties & Fields

    private static readonly Lazy<ImmutableArray<LayoutPreset>> PRESETS = new(Load);

    /// <summary>
    /// Gets all presets.
    /// </summary>
    public static ImmutableArray<LayoutPreset> All => PRESETS.Value;

    #endregion

    #region Methods

    /// <summary>
    /// Gets the preset with the specified name, the case is ignored.
    /// </summary>
    /// <param name="name">The name of the preset, like "keyboard".</param>
    /// <param name="preset">The preset if it exists.</param>
    /// <returns><c>true</c> if the preset exists; otherwise, <c>false</c>.</returns>
    public static bool TryGet(string name, [NotNullWhen(true)] out LayoutPreset? preset)
    {
        ArgumentNullException.ThrowIfNull(name);

        preset = All.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        return preset != null;
    }

    private static ImmutableArray<LayoutPreset> Load()
        => [.. NAMES.Select(name =>
        {
            using Stream stream = typeof(LayoutPresets).Assembly.GetManifestResourceStream($"Presets.{name}.json")
                               ?? throw new InvalidOperationException($"The preset '{name}' is not embedded.");
            using StreamReader reader = new(stream);
            return new LayoutPreset(name, reader.ReadToEnd());
        })];

    #endregion
}
