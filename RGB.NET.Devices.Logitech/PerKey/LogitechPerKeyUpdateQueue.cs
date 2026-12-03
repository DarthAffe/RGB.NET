using RGB.NET.Core.Provider;
using RGB.NET.Devices.Logitech.Native;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the per-key devices of the SDK.
/// </summary>
internal sealed class LogitechPerKeyUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly _LogitechGSDK _sdk;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LogitechPerKeyUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue. The SDK has one target device for all calls, so all queues have to share it.</param>
    /// <param name="sdk">The SDK used to write the keys.</param>
    internal LogitechPerKeyUpdateQueue(DeviceUpdateLoop loop, _LogitechGSDK sdk)
        : base(loop, _LogitechGSDK.COLOR_RESOLUTION)
    {
        this._sdk = sdk;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        if (!_sdk.SetTargetDevice(LogitechDeviceCaps.PerKeyRGB)) return UpdateResult.SessionLost;

        // A failed key does not tell whether the device is gone, the mapping contains keys most keyboards do not have
        foreach (LedUpdate<int> update in batch.Changed)
            _sdk.SetLightingForKeyWithKeyName(update.Key, update.Color);

        return UpdateResult.Ok;
    }

    #endregion
}
