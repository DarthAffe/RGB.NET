// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Represents the changes of a <see cref="DeviceLayout"/> for keyboards with a specific <see cref="KeyboardLayoutType"/>.
/// </summary>
public sealed class LayoutVariant
{
    #region Properties & Fields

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
