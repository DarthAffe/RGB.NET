using System;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.Razer;

/// <summary>
/// Contains the rules detecting Razer-devices that are not part of the definitions.
/// </summary>
internal static class RazerDeviceDetection
{
    #region Methods

    /// <summary>
    /// Creates the definition of a device from the kind its LampArray reports.
    /// </summary>
    /// <remarks>
    /// Kinds without a matching endpoint are left to the product id.
    /// </remarks>
    internal static HidDeviceDefinition<RazerDeviceData>? FromLampArray(HidUnknownDevice device, HidLampArrayAttributes attributes)
        => attributes.Kind switch
        {
            LampArrayKind.Keyboard => Create(device, RGBDeviceType.Keyboard, RazerEndpointType.Keyboard),
            LampArrayKind.Mouse => Create(device, RGBDeviceType.Mouse, RazerEndpointType.Mouse),
            LampArrayKind.Headset => Create(device, RGBDeviceType.Headset, RazerEndpointType.Headset),
            LampArrayKind.Speaker => Create(device, RGBDeviceType.Speaker, RazerEndpointType.ChromaLink),
            _ => null
        };

    /// <summary>
    /// Creates the definition of a device from the range its product id is in.
    /// </summary>
    internal static HidDeviceDefinition<RazerDeviceData>? FromProductId(HidUnknownDevice device)
    {
        RazerEndpointType endpoint = GetEndpoint(device.ProductId);
        return endpoint == RazerEndpointType.None ? null : Create(device, GetDeviceType(endpoint), endpoint);
    }

    /// <summary>
    /// Gets the endpoint of the range the specified product id is in.
    /// </summary>
    /// <remarks>
    /// Keypads, speakers and docks do not follow the ranges. The known ones are defined.
    /// </remarks>
    /// <param name="productId">The product id.</param>
    /// <returns>The endpoint, <see cref="RazerEndpointType.None"/> if the id is not in a known range.</returns>
    internal static RazerEndpointType GetEndpoint(int productId)
        => (productId >> 8) switch
        {
            0x00 => RazerEndpointType.Mouse,
            0x01 or 0x02 or 0x0A => RazerEndpointType.Keyboard,
            0x05 => RazerEndpointType.Headset,
            0x0C => RazerEndpointType.Mousepad,
            0x0F => RazerEndpointType.ChromaLink,
            _ => RazerEndpointType.None
        };

    /// <summary>
    /// Gets the model of the device from its product name without the manufacturer.
    /// </summary>
    internal static string GetModel(HidUnknownDevice device)
    {
        string? name = device.ProductName;
        if (string.IsNullOrWhiteSpace(name)) return $"Unknown Device {device.ProductId:X4}";

        return name.StartsWith("Razer ", StringComparison.OrdinalIgnoreCase) && (name.Length > 6) ? name[6..].Trim() : name;
    }

    private static HidDeviceDefinition<RazerDeviceData> Create(HidUnknownDevice device, RGBDeviceType deviceType, RazerEndpointType endpoint)
        => new(device.VendorId, device.ProductId, deviceType, GetModel(device), new RazerDeviceData(GetLedMapping(endpoint), endpoint));

    private static RGBDeviceType GetDeviceType(RazerEndpointType endpoint)
        => endpoint switch
        {
            RazerEndpointType.Keyboard => RGBDeviceType.Keyboard,
            RazerEndpointType.Mouse => RGBDeviceType.Mouse,
            RazerEndpointType.Headset => RGBDeviceType.Headset,
            RazerEndpointType.Mousepad => RGBDeviceType.Mousepad,
            _ => RGBDeviceType.Unknown
        };

    private static LedMapping<int> GetLedMapping(RazerEndpointType endpoint)
        => endpoint switch
        {
            RazerEndpointType.Keyboard => LedMappings.Keyboard,
            RazerEndpointType.Mouse => LedMappings.Mouse,
            _ => LedMapping<int>.Empty
        };

    #endregion
}
