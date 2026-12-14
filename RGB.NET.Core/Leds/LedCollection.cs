using System;
using System.Collections;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <summary>
/// Represents the immutable set of LEDs of a device in slot order.
/// </summary>
public sealed class LedCollection : IReadOnlyList<Led>
{
    #region Properties & Fields

    /// <summary>
    /// Gets a collection without LEDs.
    /// </summary>
    public static LedCollection Empty { get; } = new([]);

    private readonly ImmutableArray<Led> _leds;
    private readonly FrozenDictionary<LedId, Led> _ledsById;

    /// <inheritdoc />
    public int Count => _leds.Length;

    #endregion

    #region Indexer

    /// <summary>
    /// Gets the <see cref="Led"/> in the specified slot.
    /// </summary>
    /// <param name="index">The slot of the LED.</param>
    public Led this[int index] => _leds[index];

    /// <summary>
    /// Gets the <see cref="Led"/> with the specified <see cref="LedId"/>.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <returns>The LED or <c>null</c> if the device has no LED with this id.</returns>
    public Led? this[LedId id] => _ledsById.GetValueOrDefault(id);

    #endregion

    #region Constructors

    internal LedCollection(ImmutableArray<Led> leds)
    {
        this._leds = leds;
        this._ledsById = leds.ToFrozenDictionary(x => x.Id);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the LEDs in slot order as a span.
    /// </summary>
    /// <returns>The LEDs.</returns>
    public ReadOnlySpan<Led> AsSpan() => _leds.AsSpan();

    /// <summary>
    /// Gets the <see cref="Led"/> with the specified <see cref="LedId"/>.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <param name="led">The LED if it was found.</param>
    /// <returns><c>true</c> if the device has a LED with this id; otherwise, <c>false</c>.</returns>
    public bool TryGet(LedId id, [NotNullWhen(true)] out Led? led) => _ledsById.TryGetValue(id, out led);

    /// <summary>
    /// Gets the first <see cref="Led"/> containing the specified location.
    /// </summary>
    /// <param name="location">The location relative to the device.</param>
    /// <returns>The LED or <c>null</c> if no LED contains the location.</returns>
    public Led? At(Point location)
    {
        foreach (Led led in _leds)
            if (led.Boundary.Contains(location))
                return led;

        return null;
    }

    /// <summary>
    /// Gets all LEDs that are covered by the specified area by at least <paramref name="minOverlap"/>.
    /// </summary>
    /// <param name="area">The area relative to the device.</param>
    /// <param name="minOverlap">The part of the LED that needs to be inside the area, from 0 to 1. 0 takes every LED that overlaps the area at all.</param>
    /// <returns>The LEDs in slot order.</returns>
    public ImmutableArray<Led> Intersecting(in Rectangle area, float minOverlap = 0.5f)
    {
        ImmutableArray<Led>.Builder leds = ImmutableArray.CreateBuilder<Led>();
        foreach (Led led in _leds)
        {
            // LEDs outside of the area are 0 too, but never overlap
            float overlap = led.Boundary.CalculateIntersectPercentage(area);
            if ((overlap > 0) && (overlap >= minOverlap))
                leds.Add(led);
        }

        return leds.DrainToImmutable();
    }

    /// <summary>
    /// Returns an enumerator over the LEDs in slot order.
    /// </summary>
    /// <returns>The enumerator.</returns>
    public ImmutableArray<Led>.Enumerator GetEnumerator() => _leds.GetEnumerator();

    /// <inheritdoc />
    IEnumerator<Led> IEnumerable<Led>.GetEnumerator() => ((IEnumerable<Led>)_leds).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)_leds).GetEnumerator();

    #endregion

    /// <summary>
    /// Represents the changes to the LEDs of a device, applied in one step by <see cref="IRGBDevice.ConfigureLeds"/>.
    /// </summary>
    /// <remarks>
    /// It is only valid during the call to <see cref="IRGBDevice.ConfigureLeds"/>.
    /// </remarks>
    public sealed class Builder
    {
        #region Properties & Fields

        private readonly List<Led> _leds;
        private readonly Dictionary<LedId, Led> _ledsById;

        private readonly List<Led> _added = [];
        private readonly List<Led> _removed = [];
        private readonly Dictionary<Led, Original> _originals = [];

        private bool _isCompleted;

        private readonly RGBDevice _device;
        /// <summary>
        /// Gets the device whose LEDs are configured.
        /// </summary>
        public IRGBDevice Device => _device;

        /// <summary>
        /// Gets the LEDs as they are now in slot order.
        /// </summary>
        /// <remarks>
        /// This includes the ones added and excludes the ones removed so far.
        /// It changes with <see cref="Add"/> and <see cref="Remove"/>, so LEDs cannot be removed while it is enumerated.
        /// </remarks>
        public IReadOnlyList<Led> Leds { get; }

        /// <summary>
        /// Gets the number of LEDs.
        /// </summary>
        public int Count => _leds.Count;

        /// <summary>
        /// Gets a bool indicating whether only the placement of existing LEDs changed.
        /// </summary>
        internal bool IsPlacementOnly => (_added.Count == 0) && (_removed.Count == 0);

        /// <summary>
        /// Gets the LEDs that were added.
        /// </summary>
        internal ImmutableArray<Led> Added => [.. _added];

        /// <summary>
        /// Gets the LEDs that were removed.
        /// </summary>
        internal ImmutableArray<Led> Removed => [.. _removed];

        /// <summary>
        /// Gets the size set with <see cref="SetDeviceSize"/>, <c>null</c> if it was not set.
        /// </summary>
        internal Size? DeviceSize { get; private set; }

        /// <summary>
        /// Gets a bool indicating whether <see cref="SetMetadata(object)"/> was called.
        /// </summary>
        internal bool IsMetadataSet { get; private set; }

        /// <summary>
        /// Gets the metadata set with <see cref="SetMetadata(object)"/>.
        /// </summary>
        internal object? Metadata { get; private set; }

        #endregion

        #region Indexer

        /// <summary>
        /// Gets the <see cref="Led"/> with the specified <see cref="LedId"/>.
        /// </summary>
        /// <param name="id">The id of the LED.</param>
        /// <returns>The LED or <c>null</c> if there is no LED with this id.</returns>
        public Led? this[LedId id] => _ledsById.GetValueOrDefault(id);

        #endregion

        #region Constructors

        internal Builder(RGBDevice device, LedCollection leds)
        {
            this._device = device;
            this._leds = [.. leds];
            this._ledsById = new Dictionary<LedId, Led>(leds._ledsById);
            this.Leds = _leds.AsReadOnly();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Adds a new <see cref="Led"/>.
        /// </summary>
        /// <remarks>
        /// New LEDs get the slots after all existing ones, in the order they are added.
        /// </remarks>
        /// <param name="id">The id of the LED.</param>
        /// <param name="location">The location of the LED relative to the device.</param>
        /// <param name="size">The size of the LED.</param>
        /// <returns>The new LED.</returns>
        public Led Add(LedId id, Point location, Size size)
        {
            ThrowIfCompleted();
            if (id == LedId.Invalid) throw new ArgumentException("The id of a LED cannot be invalid.", nameof(id));
            if (_ledsById.ContainsKey(id)) throw new ArgumentException($"The device already has a LED '{id}'.", nameof(id));

            Led led = new(_device, id, location, size);
            _leds.Add(led);
            _ledsById.Add(id, led);
            _added.Add(led);
            return led;
        }

        /// <summary>
        /// Removes the <see cref="Led"/> with the specified <see cref="LedId"/>.
        /// </summary>
        /// <param name="id">The id of the LED.</param>
        /// <returns><c>true</c> if the LED was removed; otherwise, <c>false</c>.</returns>
        public bool Remove(LedId id)
        {
            ThrowIfCompleted();
            if (!_ledsById.Remove(id, out Led? led)) return false;

            _leds.Remove(led);
            if (!_added.Remove(led))
                _removed.Add(led);

            return true;
        }

        /// <summary>
        /// Changes the location and size of a LED of this builder.
        /// </summary>
        /// <remarks>
        /// The change is visible on the LED right away. Its notifications are raised once <see cref="IRGBDevice.ConfigureLeds"/> completes,
        /// and a failed <see cref="IRGBDevice.ConfigureLeds"/> puts the LED back where it was.
        /// </remarks>
        /// <param name="led">The LED to place.</param>
        /// <param name="location">The new location relative to the device.</param>
        /// <param name="size">The new size.</param>
        /// <exception cref="ArgumentException"><paramref name="led"/> is not one of the LEDs of this builder.</exception>
        public void Place(Led led, Point location, Size size)
        {
            Track(led);
            led.Place(location, size);
        }

        /// <summary>
        /// Changes the location, size and shape of a LED of this builder.
        /// </summary>
        /// <remarks>
        /// The change is visible on the LED right away. Its notifications are raised once <see cref="IRGBDevice.ConfigureLeds"/> completes,
        /// and a failed <see cref="IRGBDevice.ConfigureLeds"/> puts the LED back as it was.
        /// </remarks>
        /// <param name="led">The LED to place.</param>
        /// <param name="location">The new location relative to the device.</param>
        /// <param name="size">The new size.</param>
        /// <param name="shape">The new shape.</param>
        /// <param name="shapeData">The data of a <see cref="Shape.Custom"/> shape.</param>
        /// <exception cref="ArgumentException"><paramref name="led"/> is not one of the LEDs of this builder.</exception>
        public void Place(Led led, Point location, Size size, Shape shape, string? shapeData)
        {
            Track(led);
            led.Place(location, size);
            led.SetShape(shape, shapeData);
        }

        /// <summary>
        /// Changes the <see cref="Led.LayoutMetadata"/> of a LED of this builder.
        /// </summary>
        /// <remarks>
        /// The change is visible on the LED right away, a failed <see cref="IRGBDevice.ConfigureLeds"/> puts the old metadata back.
        /// </remarks>
        /// <param name="led">The LED to change.</param>
        /// <param name="metadata">The new metadata.</param>
        /// <exception cref="ArgumentException"><paramref name="led"/> is not one of the LEDs of this builder.</exception>
        public void SetMetadata(Led led, object? metadata)
        {
            Track(led);
            led.LayoutMetadata = metadata;
        }

        /// <summary>
        /// Sets the <see cref="IRGBDevice.Size"/> of the device.
        /// </summary>
        /// <remarks>
        /// It is applied once <see cref="IRGBDevice.ConfigureLeds"/> completes, a failed <see cref="IRGBDevice.ConfigureLeds"/> keeps the old size.
        /// </remarks>
        /// <param name="size">The new size.</param>
        public void SetDeviceSize(Size size)
        {
            ThrowIfCompleted();
            DeviceSize = size;
        }

        /// <summary>
        /// Sets the <see cref="IRGBDevice.LayoutMetadata"/> of the device.
        /// </summary>
        /// <remarks>
        /// It is applied once <see cref="IRGBDevice.ConfigureLeds"/> completes, a failed <see cref="IRGBDevice.ConfigureLeds"/> keeps the old metadata.
        /// </remarks>
        /// <param name="metadata">The new metadata.</param>
        public void SetMetadata(object? metadata)
        {
            ThrowIfCompleted();
            IsMetadataSet = true;
            Metadata = metadata;
        }

        // Remembers how an existing LED was, new ones are dropped if the configuration fails
        private void Track(Led led)
        {
            ArgumentNullException.ThrowIfNull(led);
            ThrowIfCompleted();
            if (!_ledsById.TryGetValue(led.Id, out Led? current) || (current != led)) throw new ArgumentException($"The LED '{led.Id}' is not part of this builder.", nameof(led));

            if (led.Index >= 0)
                _originals.TryAdd(led, new Original(led.Location, led.Size, led.Shape, led.ShapeData, led.LayoutMetadata));
        }

        /// <summary>
        /// Completes the builder and creates the new collection.
        /// </summary>
        /// <returns>The LEDs in slot order.</returns>
        internal LedCollection Complete()
        {
            _isCompleted = true;
            return new LedCollection([.. _leds]);
        }

        /// <summary>
        /// Completes the builder and keeps the current collection.
        /// </summary>
        /// <remarks>
        /// Only valid if <see cref="IsPlacementOnly"/>.
        /// </remarks>
        internal void CompletePlacement() => _isCompleted = true;

        /// <summary>
        /// Completes the builder without applying the changes.
        /// </summary>
        /// <remarks>
        /// LEDs that were changed are put back.
        /// </remarks>
        internal void Discard()
        {
            _isCompleted = true;
            foreach ((Led led, Original original) in _originals)
            {
                led.Place(original.Location, original.Size);
                led.SetShape(original.Shape, original.ShapeData);
                led.LayoutMetadata = original.Metadata;
            }
        }

        private void ThrowIfCompleted()
        {
            if (_isCompleted) throw new InvalidOperationException("The builder can only be used inside ConfigureLeds.");
        }

        #endregion

        private readonly record struct Original(Point Location, Size Size, Shape Shape, string? ShapeData, object? Metadata);
    }
}
