using System;
using System.Threading;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Novation.Native;

namespace RGB.NET.Devices.Novation;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue performing updates for midi devices.
/// </summary>
/// <remarks>
/// Every changed LED is sent as a short message whose velocity is the color. A LED is only sent if its velocity changed, except in a flush.
/// </remarks>
internal abstract class MidiUpdateQueue : UpdateQueue<NovationLedKey>
{
    #region Constants

    // control change 0 with the value 0 turns all LEDs off
    private const uint RESET_MESSAGE = 0xB0;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly IMidiOutputPorts _ports;
    private readonly Action<MidiUpdateQueue> _disposed;

    // the last velocity sent per key index, -1 if it isn't known
    private readonly short[] _velocities = new short[256];

    private IMidiOutput? _output;

    /// <summary>
    /// Gets the id of the device this queue is performing updates for.
    /// </summary>
    internal DeviceId DeviceId { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="MidiUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="ports">The MIDI ports the port of the device is opened from.</param>
    /// <param name="deviceId">The id of the device this queue is performing updates for.</param>
    /// <param name="disposed">Called once the queue is disposed.</param>
    protected MidiUpdateQueue(DeviceUpdateLoop loop, IMidiOutputPorts ports, DeviceId deviceId, Action<MidiUpdateQueue> disposed)
        : base(loop)
    {
        this._ports = ports;
        this.DeviceId = deviceId;
        this._disposed = disposed;

        _velocities.AsSpan().Fill(-1);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens the port of the specified description. A port that is opened already is closed without a reset, since it's usually gone.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <exception cref="RGBDeviceException">The port can't be opened.</exception>
    internal void Open(NovationDeviceDescriptor descriptor)
    {
        lock (_lock)
        {
            _output?.Dispose();
            _output = null;

            _output = _ports.Open(descriptor.PortIndex, descriptor.PortName);
            _velocities.AsSpan().Fill(-1);
        }
    }

    /// <summary>
    /// Turns all LEDs off and closes the port, so other applications can use it.
    /// </summary>
    internal void Close()
    {
        lock (_lock)
        {
            if (_output == null) return;

            _output.Send(RESET_MESSAGE);
            _output.Dispose();
            _output = null;
        }
    }

    /// <summary>
    /// Gets the velocity showing the specified color on the device.
    /// </summary>
    /// <param name="color">The opaque color.</param>
    /// <returns>The velocity from 0 to 127.</returns>
    protected abstract byte GetVelocity(Color color);

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<NovationLedKey> batch)
    {
        lock (_lock)
        {
            // the port couldn't be opened again after the control was resumed
            if (_output == null) return UpdateResult.DeviceGone;

            foreach (LedUpdate<NovationLedKey> update in batch.Changed)
            {
                NovationLedKey key = update.Key;
                byte velocity = GetVelocity(update.Color);
                if (!batch.IsFlush && (_velocities[key.Index] == velocity)) continue;

                uint result = _output.Send(key.CreateMessage(velocity));
                if (result != _WinMM.MMSYSERR_NOERROR) return GetResult(result);

                _velocities[key.Index] = velocity;
            }

            return UpdateResult.Ok;
        }
    }

    /// <summary>
    /// Gets the result of a failed send.
    /// </summary>
    /// <param name="result">The MMRESULT of the send.</param>
    /// <returns>The result.</returns>
    internal static UpdateResult GetResult(uint result)
        => result switch
        {
            // the device was unplugged
            _WinMM.MMSYSERR_BADDEVICEID => UpdateResult.DeviceGone,
            _WinMM.MMSYSERR_INVALHANDLE => UpdateResult.DeviceGone,
            _WinMM.MMSYSERR_NODRIVER => UpdateResult.DeviceGone,
            _WinMM.MIDIERR_NODEVICE => UpdateResult.DeviceGone,

            _ => UpdateResult.Retry
        };

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        Close();
        _disposed(this);
    }

    #endregion
}
