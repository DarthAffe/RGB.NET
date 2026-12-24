using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.CorsairLegacy.Native;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the LEDs of a Corsair-device into the buffer of the SDK.
/// </summary>
/// <remarks>
/// Only the changed LEDs are written. The provider flushes the buffer of all devices once per update pass.
/// Devices connected to a channel have their own queue, but share the SDK index with their controller.
/// </remarks>
internal sealed unsafe class CorsairUpdateQueue : UpdateQueue<CorsairLedId>
{
    #region Properties & Fields

    private volatile _CUESDK _sdk;
    private readonly int _deviceIndex;
    private readonly _CorsairLedColor[] _colors;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CorsairUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue. The buffer of the SDK is flushed for all devices at once, so all queues have to share it.</param>
    /// <param name="sdk">The SDK used to write the LEDs.</param>
    /// <param name="descriptor">The description of the device.</param>
    internal CorsairUpdateQueue(DeviceUpdateLoop loop, _CUESDK sdk, CorsairDeviceDescriptor descriptor)
        : base(loop)
    {
        this._sdk = sdk;
        this._deviceIndex = descriptor.CorsairDeviceIndex;

        _colors = new _CorsairLedColor[descriptor.LedMapping.Count];
    }

    #endregion

    #region Methods

    /// <summary>
    /// Writes to the specified SDK from now on.
    /// </summary>
    /// <param name="sdk">The SDK used to write the LEDs.</param>
    internal void Bind(_CUESDK sdk) => _sdk = sdk;

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<CorsairLedId> batch)
    {
        int count = 0;
        foreach (LedUpdate<CorsairLedId> update in batch.Changed)
            _colors[count++] = new _CorsairLedColor(update.Key, update.Color.R8, update.Color.G8, update.Color.B8);

        if (count == 0) return UpdateResult.Ok;

        _CUESDK sdk = _sdk;
        bool success;
        fixed (_CorsairLedColor* colors = _colors)
            success = sdk.SetLedsColorsBufferByDeviceIndex(_deviceIndex, count, colors);

        return success ? UpdateResult.Ok : GetResult(sdk.GetLastError());
    }

    /// <summary>
    /// Gets the result of a failed write.
    /// </summary>
    /// <param name="error">The error reported by the SDK.</param>
    /// <returns>The result.</returns>
    internal static UpdateResult GetResult(CorsairError error)
        => error switch
        {
            CorsairError.Success => UpdateResult.Ok,

            CorsairError.ServerNotFound => UpdateResult.SessionLost,
            CorsairError.ProtocolHandshakeMissing => UpdateResult.SessionLost,

            _ => UpdateResult.Retry
        };

    #endregion
}
