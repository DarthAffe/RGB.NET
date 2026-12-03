using System;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using RGB.NET.Core;
using RGB.NET.Devices.CorsairLegacy.Native;

namespace RGB.NET.Devices.CorsairLegacy;

/// <summary>
/// Represents a device as the CUE-SDK reports it.
/// </summary>
/// <remarks>
/// DIY-devices contain the devices of all channels.
/// </remarks>
/// <param name="Index">The index the SDK uses for the device.</param>
/// <param name="Id">The id the SDK uses for the device. It is empty if the device has none.</param>
/// <param name="Model">The model as reported by the SDK.</param>
/// <param name="Type">The type of the device.</param>
/// <param name="LedCount">The number of LEDs of the device, including the ones of its channels.</param>
/// <param name="Leds">The LEDs of the device in the order of the SDK. The ones of the device come first, followed by the ones of each channel.</param>
/// <param name="Channels">The channels of the device.</param>
internal sealed record CorsairSdkDevice(int Index, string Id, string Model, CorsairDeviceType Type, int LedCount,
                                        ImmutableArray<CorsairLedPosition> Leds, ImmutableArray<CorsairChannel> Channels)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the physical layout of keyboards and mice.
    /// </summary>
    public int PhysicalLayout { get; init; }

    /// <summary>
    /// Gets the logical layout of keyboards as set in CUE.
    /// </summary>
    public int LogicalLayout { get; init; }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the device at the specified index from the SDK.
    /// </summary>
    /// <param name="sdk">The SDK.</param>
    /// <param name="index">The index of the device.</param>
    /// <returns>The device or <c>null</c> if it does not support lighting.</returns>
    /// <exception cref="CUEException">Reading the device failed.</exception>
    internal static unsafe CorsairSdkDevice? Read(_CUESDK sdk, int index)
    {
        _CorsairDeviceInfo* info = sdk.GetDeviceInfo(index);
        if (info == null) throw new CUEException(sdk.GetLastError(), $"Failed to read the CUE device {index}.");

        return From(index, info, sdk.GetLedPositionsByDeviceIndex(index));
    }

    /// <summary>
    /// Creates the device from the specified native structures.
    /// </summary>
    /// <param name="index">The index of the device.</param>
    /// <param name="info">The device info returned by the SDK.</param>
    /// <param name="positions">The LED positions returned by the SDK, <c>null</c> if there are none.</param>
    /// <returns>The device or <c>null</c> if it does not support lighting.</returns>
    internal static unsafe CorsairSdkDevice? From(int index, _CorsairDeviceInfo* info, _CorsairLedPositions* positions)
    {
        // Everything that doesn't support lighting control is useless
        if ((((CorsairDeviceCaps)info->capsMask) & CorsairDeviceCaps.Lighting) == 0) return null;

        string model = info->model == null ? string.Empty : Marshal.PtrToStringAnsi((nint)info->model) ?? string.Empty;
        string id = ReadString(info->deviceId, _CUESDK.CORSAIR_DEVICE_ID_MAX);

        return new CorsairSdkDevice(index, id, model, info->type, info->ledsCount, ReadLeds(positions), ReadChannels(info->channels))
               {
                   PhysicalLayout = info->physicalLayout,
                   LogicalLayout = info->logicalLayout
               };
    }

    private static unsafe ImmutableArray<CorsairLedPosition> ReadLeds(_CorsairLedPositions* positions)
    {
        if ((positions == null) || (positions->pLedPosition == null) || (positions->numberOfLed <= 0)) return [];

        ImmutableArray<CorsairLedPosition>.Builder leds = ImmutableArray.CreateBuilder<CorsairLedPosition>(positions->numberOfLed);
        foreach (_CorsairLedPosition position in new ReadOnlySpan<_CorsairLedPosition>(positions->pLedPosition, positions->numberOfLed))
            leds.Add(new CorsairLedPosition(position.ledId, ToRectangle(position)));

        return leds.MoveToImmutable();
    }

    private static unsafe ImmutableArray<CorsairChannel> ReadChannels(in _CorsairChannelsInfo channelsInfo)
    {
        if ((channelsInfo.channels == null) || (channelsInfo.channelsCount <= 0)) return [];

        ImmutableArray<CorsairChannel>.Builder channels = ImmutableArray.CreateBuilder<CorsairChannel>(channelsInfo.channelsCount);
        foreach (_CorsairChannelInfo channel in new ReadOnlySpan<_CorsairChannelInfo>(channelsInfo.channels, channelsInfo.channelsCount))
        {
            int deviceCount = channel.devices == null ? 0 : Math.Max(0, channel.devicesCount);

            ImmutableArray<CorsairChannelDevice>.Builder devices = ImmutableArray.CreateBuilder<CorsairChannelDevice>(deviceCount);
            foreach (_CorsairChannelDeviceInfo device in new ReadOnlySpan<_CorsairChannelDeviceInfo>(channel.devices, deviceCount))
                devices.Add(new CorsairChannelDevice(device.type, device.deviceLedCount));

            channels.Add(new CorsairChannel(channel.totalLedsCount, devices.MoveToImmutable()));
        }

        return channels.MoveToImmutable();
    }

    private static Rectangle ToRectangle(in _CorsairLedPosition position)
    {
        //HACK DarthAffe 08.07.2018: It seems like corsair introduced a issue here - it's always 0.
        float width = position.width < 0.5f ? 10 : (float)position.width;
        float height = position.height < 0.5f ? 10 : (float)position.height;

        return new Rectangle((float)position.left, (float)position.top, width, height);
    }

    private static unsafe string ReadString(byte* value, int maxLength)
    {
        int length = new ReadOnlySpan<byte>(value, maxLength).IndexOf((byte)0);
        return Marshal.PtrToStringAnsi((nint)value, length < 0 ? maxLength : length);
    }

    #endregion
}
