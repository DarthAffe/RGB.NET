using System;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the data of a single write to a device.
/// </summary>
/// <remarks>
/// Devices that support partial updates iterate <see cref="Changed"/>.
/// Devices that always write a whole frame send <see cref="Keys"/> and <see cref="Colors"/> whenever <see cref="Changed"/> is not empty.
/// The spans are only valid during the call they are passed to.
/// The colors are always opaque: translucent colors are composited when they are committed, so devices ignore the alpha.
/// LEDs that were not driven yet are opaque black. Over transparent (<see cref="SurfaceOptions.CompositeOverBlack"/>) they are never part of <see cref="Changed"/>,
/// only devices that write whole frames send them.
/// </remarks>
/// <typeparam name="TKey">The type of the key the device uses to address its LEDs.</typeparam>
public readonly ref struct UpdateBatch<TKey>
    where TKey : notnull
{
    #region Properties & Fields

    /// <summary>
    /// Gets the changed LEDs in slot order.
    /// </summary>
    public ReadOnlySpan<LedUpdate<TKey>> Changed { get; }

    /// <summary>
    /// Gets the keys of all LEDs that can be sent in slot order.
    /// </summary>
    public ReadOnlySpan<TKey> Keys { get; }

    /// <summary>
    /// Gets the latest colors of all LEDs that can be sent in the order of <see cref="Keys"/>.
    /// </summary>
    public ReadOnlySpan<Color> Colors { get; }

    /// <summary>
    /// Gets a bool indicating whether all LEDs are part of <see cref="Changed"/>.
    /// </summary>
    /// <remarks>
    /// That is the case if the device has to be written completely.
    /// Over transparent it contains all LEDs that were driven.
    /// </remarks>
    public bool IsFlush { get; }

    /// <summary>
    /// Gets a bool indicating whether this batch is a keep-alive.
    /// </summary>
    /// <remarks>
    /// <see cref="Changed"/> may be empty in this case.
    /// </remarks>
    public bool IsHeartbeat { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateBatch{TKey}"/> struct.
    /// </summary>
    /// <param name="changed">The changed LEDs in slot order.</param>
    /// <param name="keys">The keys of all LEDs that can be sent in slot order.</param>
    /// <param name="colors">The latest colors of all LEDs that can be sent in the order of <paramref name="keys"/>.</param>
    /// <param name="isFlush">A value indicating whether all LEDs are part of <paramref name="changed"/>.</param>
    /// <param name="isHeartbeat">A value indicating whether the batch is a keep-alive.</param>
    public UpdateBatch(ReadOnlySpan<LedUpdate<TKey>> changed, ReadOnlySpan<TKey> keys, ReadOnlySpan<Color> colors, bool isFlush, bool isHeartbeat)
    {
        if (keys.Length != colors.Length) throw new ArgumentException("Keys and colors need to have the same length.", nameof(colors));

        this.Changed = changed;
        this.Keys = keys;
        this.Colors = colors;
        this.IsFlush = isFlush;
        this.IsHeartbeat = isHeartbeat;
    }

    #endregion
}
