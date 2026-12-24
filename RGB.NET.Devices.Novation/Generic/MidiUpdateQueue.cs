using System;
using System.Collections.Immutable;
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
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly IMidiOutputPorts _ports;
    private readonly Action<MidiUpdateQueue> _disposed;

    private readonly short[] _velocities = new short[256];

    private IMidiOutput? _output;
    private NovationDeviceDefinition? _definition;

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
    /// Opens the port of the specified description and prepares the device to show colors.
    /// </summary>
    /// <remarks>
    /// A port that is opened already is closed without a reset, since it is usually gone.
    /// </remarks>
    /// <param name="descriptor">The description of the device.</param>
    /// <exception cref="RGBDeviceException">The port cannot be opened or the device cannot be prepared.</exception>
    internal void Open(NovationDeviceDescriptor descriptor)
    {
        lock (_lock)
        {
            _output?.Dispose();
            _output = null;

            IMidiOutput output = _ports.Open(descriptor.PortIndex, descriptor.PortName);
            uint result = SendAll(output, descriptor.Definition.StartMessages);
            if (result != _WinMM.MMSYSERR_NOERROR)
            {
                output.Dispose();
                throw new RGBDeviceException($"Failed to set the mode of the device at the MIDI port '{descriptor.PortName}' (MMRESULT {result}).");
            }

            _output = output;
            _definition = descriptor.Definition;
            _velocities.AsSpan().Fill(-1);
        }
    }

    /// <summary>
    /// Turns all LEDs off, returns the device to its normal operation and closes the port.
    /// </summary>
    /// <remarks>
    /// Other applications can use it afterwards.
    /// </remarks>
    internal void Close()
    {
        lock (_lock)
        {
            if ((_output == null) || (_definition == null)) return;

            TurnOff(_output, _definition.Layout);
            SendAll(_output, _definition.StopMessages);
            _output.Dispose();
            _output = null;
        }
    }

    private static uint SendAll(IMidiOutput output, ImmutableArray<byte[]> messages)
    {
        foreach (byte[] message in messages)
        {
            uint result = output.SendSysEx(message);
            if (result != _WinMM.MMSYSERR_NOERROR) return result;
        }

        return _WinMM.MMSYSERR_NOERROR;
    }

    /// <summary>
    /// Turns all LEDs off.
    /// </summary>
    /// <param name="output">The port of the device.</param>
    /// <param name="layout">The LEDs of the device.</param>
    protected abstract void TurnOff(IMidiOutput output, LaunchpadLayout layout);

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
            // The port could not be opened again after the control was resumed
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
