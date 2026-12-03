// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a group containing arbitrary LEDs.
/// </summary>
public sealed class ListLedGroup : LedGroup
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly HashSet<Led> _ledSet = [];
    private readonly List<Led> _ledList = [];
    private ImmutableArray<Led> _leds = [];

    /// <inheritdoc />
    /// <remarks>
    /// The LEDs are in the order they were added.
    /// </remarks>
    public override ImmutableArray<Led> Leds
    {
        get
        {
            ImmutableArray<Led> leds = _leds;
            if (!leds.IsDefault) return leds;

            lock (_lock)
            {
                if (_leds.IsDefault)
                    _leds = [.. _ledList];

                return _leds;
            }
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ListLedGroup"/> class.
    /// </summary>
    /// <param name="surface">The surface to attach this group to or <c>null</c> if it is not attached on creation.</param>
    /// <param name="leds">The initial LEDs of this group.</param>
    public ListLedGroup(RGBSurface? surface = null, IEnumerable<Led>? leds = null)
    {
        if (leds != null)
            Add(leds);

        if (surface != null)
            Attach(surface);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds the specified LED.
    /// </summary>
    /// <param name="led">The LED to add.</param>
    /// <returns><c>true</c> if the LED was added; <c>false</c> if it is already part of this group.</returns>
    public bool Add(Led led)
    {
        ArgumentNullException.ThrowIfNull(led);

        lock (_lock)
        {
            if (!_ledSet.Add(led)) return false;

            _ledList.Add(led);
            _leds = default;
            return true;
        }
    }

    /// <summary>
    /// Adds the specified LEDs.
    /// </summary>
    /// <param name="leds">The LEDs to add.</param>
    /// <returns>The number of LEDs that were added.</returns>
    public int Add(IEnumerable<Led> leds)
    {
        ArgumentNullException.ThrowIfNull(leds);

        lock (_lock)
        {
            int count = 0;
            foreach (Led led in leds)
                if ((led != null) && _ledSet.Add(led))
                {
                    _ledList.Add(led);
                    count++;
                }

            if (count > 0)
                _leds = default;

            return count;
        }
    }

    /// <summary>
    /// Removes the specified LED.
    /// </summary>
    /// <param name="led">The LED to remove.</param>
    /// <returns><c>true</c> if the LED was removed; <c>false</c> if it is not part of this group.</returns>
    public bool Remove(Led led)
    {
        lock (_lock)
        {
            if (!_ledSet.Remove(led)) return false;

            _ledList.Remove(led);
            _leds = default;
            return true;
        }
    }

    /// <summary>
    /// Removes the specified LEDs.
    /// </summary>
    /// <param name="leds">The LEDs to remove.</param>
    /// <returns>The number of LEDs that were removed.</returns>
    public int Remove(IEnumerable<Led> leds)
    {
        ArgumentNullException.ThrowIfNull(leds);

        lock (_lock)
        {
            int count = 0;
            foreach (Led led in leds)
                if ((led != null) && _ledSet.Remove(led))
                    count++;

            if (count > 0)
            {
                _ledList.RemoveAll(led => !_ledSet.Contains(led));
                _leds = default;
            }

            return count;
        }
    }

    /// <summary>
    /// Checks whether the specified LED is part of this group.
    /// </summary>
    /// <param name="led">The LED to check.</param>
    /// <returns><c>true</c> if the LED is part of this group; otherwise, <c>false</c>.</returns>
    public bool Contains(Led led)
    {
        lock (_lock)
            return _ledSet.Contains(led);
    }

    /// <summary>
    /// Removes all LEDs.
    /// </summary>
    public void Clear()
    {
        lock (_lock)
        {
            _ledSet.Clear();
            _ledList.Clear();
            _leds = [];
        }
    }

    #endregion
}
