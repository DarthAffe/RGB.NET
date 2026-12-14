using System;
using System.Collections;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace RGB.NET.HID;

/// <summary>
/// Represents an immutable set of <see cref="HidDeviceDefinition{TData}"/> looked up by vendor and product id.
/// </summary>
/// <typeparam name="TData">The type of the provider-specific data added to the HID-devices.</typeparam>
public sealed class HidDeviceDefinitions<TData> : IEnumerable<HidDeviceDefinition<TData>>
{
    #region Properties & Fields

    private readonly FrozenDictionary<(int VendorId, int ProductId), HidDeviceDefinition<TData>> _definitions;

    /// <summary>
    /// Gets the number of definitions in this set.
    /// </summary>
    public int Count => _definitions.Count;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="HidDeviceDefinitions{TData}"/> class.
    /// </summary>
    /// <param name="definitions">The definitions contained in this set.</param>
    /// <exception cref="ArgumentException">Thrown if a vendor and product id is defined more than once.</exception>
    public HidDeviceDefinitions(IEnumerable<HidDeviceDefinition<TData>> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        Dictionary<(int, int), HidDeviceDefinition<TData>> map = [];
        foreach (HidDeviceDefinition<TData> definition in definitions)
            if (!map.TryAdd((definition.VendorId, definition.ProductId), definition))
                throw new ArgumentException($"The device {definition.VendorId:X4}:{definition.ProductId:X4} is defined more than once.", nameof(definitions));

        _definitions = map.ToFrozenDictionary();
    }

    private HidDeviceDefinitions(FrozenDictionary<(int, int), HidDeviceDefinition<TData>> definitions)
    {
        this._definitions = definitions;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the definition of the device with the specified vendor and product id.
    /// </summary>
    /// <param name="vendorId">The vendor id of the device.</param>
    /// <param name="productId">The product id of the device.</param>
    /// <param name="definition">Contains the definition if the device is defined.</param>
    /// <returns><c>true</c> if the device is defined; otherwise <c>false</c>.</returns>
    public bool TryGet(int vendorId, int productId, [NotNullWhen(true)] out HidDeviceDefinition<TData>? definition)
        => _definitions.TryGetValue((vendorId, productId), out definition);

    /// <summary>
    /// Creates a new set containing the definitions of this set and the specified ones.
    /// </summary>
    /// <remarks>
    /// The additional definitions replace those with the same vendor and product id. If an id is added more than once, the last one wins.
    /// </remarks>
    /// <param name="additional">The definitions to add.</param>
    /// <returns>The new set.</returns>
    public HidDeviceDefinitions<TData> With(IEnumerable<HidDeviceDefinition<TData>> additional)
    {
        ArgumentNullException.ThrowIfNull(additional);

        Dictionary<(int, int), HidDeviceDefinition<TData>> map = new(_definitions);
        foreach (HidDeviceDefinition<TData> definition in additional)
            map[(definition.VendorId, definition.ProductId)] = definition;

        return new HidDeviceDefinitions<TData>(map.ToFrozenDictionary());
    }

    /// <inheritdoc />
    public IEnumerator<HidDeviceDefinition<TData>> GetEnumerator() => ((IEnumerable<HidDeviceDefinition<TData>>)_definitions.Values).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    #endregion
}
