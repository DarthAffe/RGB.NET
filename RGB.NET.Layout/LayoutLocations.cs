using System;
using System.Collections.Generic;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Holds where the properties and LEDs of a JSON layout are written, so tools can point to them.
/// </summary>
internal sealed class LayoutLocations
{
    #region Properties & Fields

    private readonly Dictionary<string, (int Line, int Position)> _properties = new(StringComparer.Ordinal);
    private readonly Dictionary<(KeyboardLayoutType Variant, string Name), (int Line, int Position)> _variantProperties = [];
    private readonly Dictionary<KeyboardLayoutType, Dictionary<string, (int Line, int Position)>> _leds = [];

    #endregion

    #region Methods

    /// <summary>
    /// Tries to get where a property of the layout is written.
    /// </summary>
    /// <param name="name">The name of the property, like "image".</param>
    /// <param name="location">The line and position of the name of the property.</param>
    /// <returns><c>true</c> if the layout has the property; otherwise, <c>false</c>.</returns>
    internal bool TryGetProperty(string name, out (int Line, int Position) location) => _properties.TryGetValue(name, out location);

    /// <summary>
    /// Tries to get where a property of a variant is written.
    /// </summary>
    /// <param name="variant">The variant.</param>
    /// <param name="name">The name of the property, like "image".</param>
    /// <param name="location">The line and position of the name of the property.</param>
    /// <returns><c>true</c> if the variant has the property; otherwise, <c>false</c>.</returns>
    internal bool TryGetProperty(KeyboardLayoutType variant, string name, out (int Line, int Position) location) => _variantProperties.TryGetValue((variant, name), out location);

    /// <summary>
    /// Tries to get where a LED is defined.
    /// </summary>
    /// <param name="variant">The variant defining the LED or <see cref="KeyboardLayoutType.Unknown"/> for the LEDs of the layout.</param>
    /// <param name="id">The id of the LED, the case is ignored.</param>
    /// <param name="location">The line and position of the id or, for numbered LEDs, of "first".</param>
    /// <returns><c>true</c> if the LED is defined there; otherwise, <c>false</c>.</returns>
    internal bool TryGetLed(KeyboardLayoutType variant, string id, out (int Line, int Position) location)
    {
        location = default;
        return _leds.TryGetValue(variant, out Dictionary<string, (int Line, int Position)>? leds) && leds.TryGetValue(id, out location);
    }

    internal void AddProperty(string name, (int Line, int Position) location) => _properties[name] = location;

    internal void AddProperty(KeyboardLayoutType variant, string name, (int Line, int Position) location) => _variantProperties[(variant, name)] = location;

    internal void AddLed(KeyboardLayoutType variant, string id, (int Line, int Position) location)
    {
        if (!_leds.TryGetValue(variant, out Dictionary<string, (int Line, int Position)>? leds))
            _leds[variant] = leds = new Dictionary<string, (int Line, int Position)>(StringComparer.OrdinalIgnoreCase);

        leds.TryAdd(id, location);
    }

    #endregion
}
