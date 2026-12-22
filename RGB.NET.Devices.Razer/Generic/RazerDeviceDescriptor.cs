using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Razer-device.
/// </summary>
/// <remarks>
/// The SDK only addresses endpoints, not single devices, so the endpoint is the hardware key and there is at most one device per endpoint.
/// </remarks>
public sealed record RazerDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the SDK endpoint used to drive the device.
    /// </summary>
    public RazerEndpointType Endpoint { get; }

    /// <summary>
    /// Gets the mapping of the LEDs to the matrix locations of the device.
    /// </summary>
    /// <remarks>
    /// Mousepads, headsets, keypads and ChromaLink devices use all LEDs of their endpoint if it is empty.
    /// </remarks>
    public LedMapping<int> LedMapping { get; }

    #endregion

    #region Constructors

    internal RazerDeviceDescriptor(string provider, RGBDeviceType deviceType, string model, RazerDeviceData data)
        : base(new DeviceId(provider, data.Endpoint.ToString()), deviceType, "Razer", model)
    {
        this.Endpoint = data.Endpoint;
        this.LedMapping = data.LedMapping;

        if (data.LedMapping.Count > 0)
            LedSignature = LedSetSignature.From([.. data.LedMapping.LedIds]);
    }

    #endregion
}
