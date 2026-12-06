using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace RGB.NET.HID;

/// <summary>
/// Represents how a <see cref="HidDeviceWatcher{TDescriptor,TData}"/> detects devices of known vendors that are not part of its definitions.
/// </summary>
/// <remarks>
/// A device is detected once per vendor and product id: first by its LampArray, then by the product id rule. The first one returning a definition wins.
/// If its LampArray cannot be read or the detection throws, the device is detected again after <see cref="HidDeviceWatcherOptions{TData}.DescribeRetryInterval"/> or the next change of the device list.
/// All HID-interfaces of the device then use that definition.
/// </remarks>
/// <typeparam name="TData">The type of the provider-specific data of the definitions.</typeparam>
public sealed class HidDeviceDetection<TData>
{
    #region Properties & Fields

    /// <summary>
    /// Gets the vendor ids of the devices that are detected.
    /// </summary>
    public FrozenSet<int> VendorIds { get; }

    /// <summary>
    /// Gets the ways that are used to detect devices.
    /// </summary>
    public HidDetectionModes Modes { get; init; } = HidDetectionModes.All;

    /// <summary>
    /// Gets the function creating the definition of a device from its LampArray.
    /// </summary>
    /// <remarks>
    /// <c>null</c> skips the LampArray. If it returns <c>null</c> the product id rule is used.
    /// </remarks>
    public Func<HidUnknownDevice, HidLampArrayAttributes, HidDeviceDefinition<TData>?>? FromLampArray { get; init; }

    /// <summary>
    /// Gets the function creating the definition of a device from its ids.
    /// </summary>
    /// <remarks>
    /// <c>null</c> if the provider has no rule. If it returns <c>null</c> the device is skipped.
    /// </remarks>
    public Func<HidUnknownDevice, HidDeviceDefinition<TData>?>? FromProductId { get; init; }

    /// <summary>
    /// Gets a bool indicating whether devices are detected by their LampArray.
    /// </summary>
    internal bool UsesLampArray => ((Modes & HidDetectionModes.LampArray) != 0) && (FromLampArray != null);

    /// <summary>
    /// Gets a bool indicating whether devices are detected by the product id rule.
    /// </summary>
    internal bool UsesProductId => ((Modes & HidDetectionModes.ProductId) != 0) && (FromProductId != null);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="HidDeviceDetection{TData}"/> class.
    /// </summary>
    /// <param name="vendorIds">The vendor ids of the devices that are detected.</param>
    public HidDeviceDetection(IEnumerable<int> vendorIds)
    {
        ArgumentNullException.ThrowIfNull(vendorIds);

        this.VendorIds = vendorIds.ToFrozenSet();
    }

    #endregion
}
