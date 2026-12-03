using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.SteelSeries.API;

namespace RGB.NET.Devices.SteelSeries;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the zones of one device type with GameSense events.
/// </summary>
/// <remarks>
/// Only the changed zones are sent. The events are written into one buffer per queue, reused for every write.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The queue is disposed by its device, the writer is released in OnDisposed.")]
internal sealed class SteelSeriesUpdateQueue : UpdateQueue<SteelSeriesLedId>
{
    #region Properties & Fields

    private readonly SteelSeriesSDK _sdk;
    private readonly SteelSeriesDeviceType _deviceType;
    private readonly ArrayBufferWriter<byte> _buffer = new();
    private readonly Utf8JsonWriter _writer;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SteelSeriesUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="sdk">The connection to the GameSense API.</param>
    /// <param name="deviceType">The device type written by this queue.</param>
    internal SteelSeriesUpdateQueue(DeviceUpdateLoop loop, SteelSeriesSDK sdk, SteelSeriesDeviceType deviceType)
        : base(loop)
    {
        this._sdk = sdk;
        this._deviceType = deviceType;

        _writer = new Utf8JsonWriter(_buffer);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<SteelSeriesLedId> batch)
    {
        // any event keeps the game alive, the heartbeat is only needed if nothing changed
        if (batch.Changed.IsEmpty)
            return batch.IsHeartbeat ? _sdk.SendHeartbeat() : UpdateResult.Ok;

        _buffer.ResetWrittenCount();
        _writer.Reset(_buffer);
        SteelSeriesSDK.WriteEvent(_writer, _deviceType, batch.Changed);
        _writer.Flush();

        return _sdk.TriggerEvent(_buffer.WrittenMemory);
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _writer.Dispose();

    #endregion
}
