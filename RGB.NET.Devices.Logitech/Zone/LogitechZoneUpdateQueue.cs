using RGB.NET.Core.Provider;
using RGB.NET.Devices.Logitech.Native;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the zones of one device type of the SDK.
/// </summary>
internal sealed class LogitechZoneUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly _LogitechGSDK _sdk;
    private readonly LogitechDeviceType _zoneType;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LogitechZoneUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue. The SDK has one target device for all calls, so all queues have to share it.</param>
    /// <param name="sdk">The SDK used to write the zones.</param>
    /// <param name="zoneType">The device type the zones are addressed with.</param>
    internal LogitechZoneUpdateQueue(DeviceUpdateLoop loop, _LogitechGSDK sdk, LogitechDeviceType zoneType)
        : base(loop, _LogitechGSDK.COLOR_RESOLUTION)
    {
        this._sdk = sdk;
        this._zoneType = zoneType;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        if (!_sdk.SetTargetDevice(LogitechDeviceCaps.All)) return UpdateResult.SessionLost;

        // Like the keys, a failed zone does not tell whether the device is gone
        foreach (LedUpdate<int> update in batch.Changed)
            _sdk.SetLightingForTargetZone(_zoneType, update.Key, update.Color);

        return UpdateResult.Ok;
    }

    #endregion
}
