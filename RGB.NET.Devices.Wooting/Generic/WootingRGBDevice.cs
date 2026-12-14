using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Wooting.Native;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc cref="RGBDevice{WootingRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a Wooting-device.
/// </summary>
public sealed class WootingRGBDevice : RGBDevice<WootingRGBDeviceInfo, int>
{
    #region Constants

    private const float LED_SIZE = 19;

    #endregion

    #region Properties & Fields

    private readonly LedMapping<(int row, int column)> _ledMapping;

    /// <summary>
    /// Gets the queue writing this device.
    /// </summary>
    internal UpdateQueue<int> DeviceQueue => Queue;

    #endregion

    #region Constructors

    internal WootingRGBDevice(WootingDeviceDescriptor descriptor, string deviceName, LedMapping<(int row, int column)> ledMapping, UpdateQueue<int> queue)
        : base(descriptor.Id, CreateDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledMapping = ledMapping;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the index of the profile that is active on the device.
    /// </summary>
    /// <remarks>
    /// It asks the device through the Wooting-SDK on the calling thread, in turn with the writes of the provider.
    /// Devices of the <see cref="WootingGrpcDeviceProvider"/> do not support it.
    /// </remarks>
    /// <param name="profile">The index of the profile, 0 is the digital profile. -1 if it could not be read.</param>
    /// <returns><c>true</c> if the profile was read; <c>false</c> if the device is not connected, the SDK does not support it or the device did not answer.</returns>
    public bool TryGetActiveProfile(out int profile)
    {
        if ((Queue is WootingNativeUpdateQueue queue) && (ConnectionState == DeviceConnectionState.Connected))
            return queue.TryGetProfile(out profile);

        profile = -1;
        return false;
    }

    private static WootingRGBDeviceInfo CreateDeviceInfo(WootingDeviceDescriptor descriptor, string deviceName)
        => descriptor.DeviceType == RGBDeviceType.Keypad ? new WootingKeypadRGBDeviceInfo(descriptor, deviceName) : new WootingKeyboardRGBDeviceInfo(descriptor, deviceName);

    /// <inheritdoc />
    /// <remarks>
    /// Wooting reports no positions, so the LEDs are placed in the grid of the color matrix, row by row.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        foreach ((LedId ledId, (int row, int column)) in _ledMapping.OrderBy(x => x.mapping))
            leds.Add(ledId, new Point(column * LED_SIZE, row * LED_SIZE), new Size(LED_SIZE));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The key is the index of the LED in the color matrix.
    /// </remarks>
    protected override bool TryResolveKey(LedId id, out int key)
    {
        key = _ledMapping.TryGetValue(id, out (int row, int column) position) ? WootingLedMappings.GetIndex(position.row, position.column) : -1;
        return key >= 0;
    }

    #endregion
}
