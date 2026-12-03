using System;
using System.Buffers;
using System.Collections.Immutable;
using RGB.NET.Devices.Corsair.Native;

namespace RGB.NET.Devices.Corsair;

/// <summary>
/// Represents a device as the iCUE-SDK reports it.
/// </summary>
/// <remarks>
/// Devices with channels contain the devices of all channels.
/// </remarks>
/// <param name="Id">The id the SDK uses for the device.</param>
/// <param name="Serial">The serial number. It is empty if the device has none.</param>
/// <param name="Model">The model as reported by the SDK.</param>
/// <param name="Type">The type of the device.</param>
/// <param name="LedCount">The number of LEDs of the device, including the ones of its channels.</param>
/// <param name="Leds">The LEDs of the device in the order of the SDK. The ones of the device come first, followed by the ones of each channel.</param>
/// <param name="Channels">The channels of the device.</param>
internal sealed record CorsairSdkDevice(string Id, string Serial, string Model, CorsairDeviceType Type, int LedCount,
                                        ImmutableArray<CorsairLedPosition> Leds, ImmutableArray<CorsairChannel> Channels)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the physical layout of keyboards.
    /// </summary>
    public CorsairPhysicalKeyboardLayout PhysicalLayout { get; init; }

    /// <summary>
    /// Gets the logical layout of keyboards as set in iCUE.
    /// </summary>
    public CorsairLogicalKeyboardLayout LogicalLayout { get; init; }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the LEDs and channels of the specified device from the SDK.
    /// </summary>
    /// <param name="sdk">The SDK.</param>
    /// <param name="info">The device as returned by the SDK.</param>
    /// <returns>The device.</returns>
    /// <exception cref="CUEException">Reading the device failed.</exception>
    internal static CorsairSdkDevice Read(_CUESDK sdk, in _CorsairDeviceInfo info)
    {
        ImmutableArray<CorsairChannel>.Builder channels = ImmutableArray.CreateBuilder<CorsairChannel>(Math.Max(0, info.channelCount));
        for (int i = 0; i < info.channelCount; i++)
            channels.Add(ReadChannel(sdk, info.id, (uint)i));

        CorsairSdkDevice device = new(info.id.ToString(), info.serial.ToString(), info.model.ToString(), info.type, info.ledCount, ReadLeds(sdk, info.id), channels.MoveToImmutable());
        if (info.type != CorsairDeviceType.Keyboard) return device;

        return device with
               {
                   PhysicalLayout = (CorsairPhysicalKeyboardLayout)sdk.ReadInt32(info.id, CorsairDevicePropertyId.PhysicalLayout),
                   LogicalLayout = (CorsairLogicalKeyboardLayout)sdk.ReadInt32(info.id, CorsairDevicePropertyId.LogicalLayout)
               };
    }

    private static CorsairChannel ReadChannel(_CUESDK sdk, in _CorsairString deviceId, uint channel)
    {
        int ledCount = sdk.ReadInt32(deviceId, CorsairDevicePropertyId.ChannelLedCount, channel);

        int deviceCount = sdk.ReadInt32(deviceId, CorsairDevicePropertyId.ChannelDeviceCount, channel);
        if (deviceCount <= 0) return new CorsairChannel(ledCount, []); // DarthAffe 10.02.2023: There seem to be an issue in the SDK where it reports empty channels and fails when getting ledCounts and device types from them

        int[] ledCounts = sdk.ReadInt32Array(deviceId, CorsairDevicePropertyId.ChannelDeviceLedCountArray, channel);
        int[] deviceTypes = sdk.ReadInt32Array(deviceId, CorsairDevicePropertyId.ChannelDeviceTypeArray, channel);

        int count = Math.Min(deviceCount, Math.Min(ledCounts.Length, deviceTypes.Length));
        ImmutableArray<CorsairChannelDevice>.Builder devices = ImmutableArray.CreateBuilder<CorsairChannelDevice>(count);
        for (int i = 0; i < count; i++)
            devices.Add(new CorsairChannelDevice((CorsairChannelDeviceType)deviceTypes[i], ledCounts[i]));

        return new CorsairChannel(ledCount, devices.MoveToImmutable());
    }

    private static ImmutableArray<CorsairLedPosition> ReadLeds(_CUESDK sdk, in _CorsairString deviceId)
    {
        _CorsairLedPosition[] buffer = ArrayPool<_CorsairLedPosition>.Shared.Rent(_CUESDK.CORSAIR_DEVICE_LEDCOUNT_MAX);
        try
        {
            CorsairError error = sdk.GetLedPositions(deviceId, buffer.AsSpan(0, _CUESDK.CORSAIR_DEVICE_LEDCOUNT_MAX), out int count);
            if (error != CorsairError.Success) throw new CUEException(error, $"Failed to read the LEDs of the iCUE device '{deviceId}'.");

            ImmutableArray<CorsairLedPosition>.Builder leds = ImmutableArray.CreateBuilder<CorsairLedPosition>(count);
            foreach (_CorsairLedPosition position in buffer.AsSpan(0, count))
                leds.Add(new CorsairLedPosition(position.id, (float)position.cx, (float)position.cy));

            return leds.MoveToImmutable();
        }
        finally
        {
            ArrayPool<_CorsairLedPosition>.Shared.Return(buffer);
        }
    }

    #endregion
}
