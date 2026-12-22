using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PlayStation;

/// <inheritdoc cref="RGBDevice{PlayStationRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a PlayStation controller.
/// </summary>
/// <remarks>
/// The lightbar is <see cref="LedId.GameController1"/>, the player LEDs of the DualSense are <see cref="LedId.GameController2"/> to <see cref="LedId.GameController6"/>, see <see cref="LedMappings"/>.
/// </remarks>
public sealed class PlayStationRGBDevice : RGBDevice<PlayStationRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly PlayStationUpdateQueue _queue;

    #endregion

    #region Constructors

    internal PlayStationRGBDevice(PlayStationDeviceDescriptor descriptor, string deviceName, PlayStationUpdateQueue queue)
        : base(descriptor.Id, new PlayStationRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._queue = queue;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// The positions only show the arrangement, the lightbar on top of the player LEDs.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        if (DeviceInfo.ControllerType == PlayStationControllerType.DualShock4)
        {
            leds.Add(LedId.GameController1, new Point(0, 0), new Size(60, 14));
            return;
        }

        leds.Add(LedId.GameController1, new Point(0, 0), new Size(80, 8));
        for (int i = 0; i < 5; i++)
            leds.Add(LedId.GameController2 + i, new Point(20 + (i * 12), 16), new Size(6, 6));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => LedMappings.Get(DeviceInfo.ControllerType).TryGetValue(id, out key);

    /// <summary>
    /// Writes the controller through the specified connection from now on.
    /// </summary>
    /// <param name="connection">The new connection to the controller.</param>
    internal void Rebind(PlayStationConnection connection) => _queue.Rebind(connection);

    /// <summary>
    /// Closes the controller until the next write.
    /// </summary>
    internal void CloseConnection() => _queue.CloseConnection();

    #endregion
}
