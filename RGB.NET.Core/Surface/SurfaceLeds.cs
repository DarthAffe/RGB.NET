using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace RGB.NET.Core;

/// <summary>
/// Represents the LEDs of all devices of a <see cref="RGBSurface"/>, in the order of the devices.
/// </summary>
/// <remarks>
/// It is a snapshot of the devices taken when it was created. Enumerating it with foreach does not allocate.
/// </remarks>
public readonly struct SurfaceLeds : IEnumerable<Led>
{
    #region Properties & Fields

    private readonly ImmutableArray<IRGBDevice> _devices;

    /// <summary>
    /// Gets the number of LEDs.
    /// </summary>
    public int Count
    {
        get
        {
            int count = 0;
            foreach (IRGBDevice device in _devices.AsSpan())
                count += device.Leds.Count;
            return count;
        }
    }

    #endregion

    #region Constructors

    internal SurfaceLeds(ImmutableArray<IRGBDevice> devices)
    {
        this._devices = devices;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Returns an enumerator over the LEDs.
    /// </summary>
    /// <returns>The enumerator.</returns>
    public Enumerator GetEnumerator() => new(_devices);

    /// <inheritdoc />
    IEnumerator<Led> IEnumerable<Led>.GetEnumerator() => GetBoxedEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetBoxedEnumerator();

    private IEnumerator<Led> GetBoxedEnumerator()
    {
        foreach (IRGBDevice device in _devices)
            foreach (Led led in device.Leds)
                yield return led;
    }

    #endregion

    /// <summary>
    /// Represents an enumerator over the LEDs of all devices.
    /// </summary>
    public struct Enumerator
    {
        #region Properties & Fields

        private readonly ImmutableArray<IRGBDevice> _devices;
        private int _deviceIndex;

        private LedCollection? _leds;
        private int _ledIndex;

        /// <summary>
        /// Gets the current LED.
        /// </summary>
        public readonly Led Current => _leds![_ledIndex];

        #endregion

        #region Constructors

        internal Enumerator(ImmutableArray<IRGBDevice> devices)
        {
            this._devices = devices.IsDefault ? [] : devices;
            this._deviceIndex = -1;
            this._ledIndex = -1;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Advances to the next LED.
        /// </summary>
        /// <returns><c>true</c> if there is a next LED; otherwise, <c>false</c>.</returns>
        public bool MoveNext()
        {
            while (true)
            {
                if ((_leds != null) && (++_ledIndex < _leds.Count)) return true;
                if (++_deviceIndex >= _devices.Length) return false;

                _leds = _devices[_deviceIndex].Leds;
                _ledIndex = -1;
            }
        }

        #endregion
    }
}
