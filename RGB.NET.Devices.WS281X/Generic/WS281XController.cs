using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X;

/// <summary>
/// Represents the connection to the controller of a <see cref="WS281XDeviceDefinition"/>.
/// </summary>
/// <remarks>
/// It outlives the devices. A rebound device uses the current connection.
/// </remarks>
// ReSharper disable once InconsistentNaming
internal abstract class WS281XController
{
    #region Properties & Fields

    /// <summary>
    /// Gets the definition of the controller.
    /// </summary>
    internal WS281XDeviceDefinition Definition { get; }

    /// <summary>
    /// Gets the index of the definition.
    /// </summary>
    /// <remarks>
    /// It is also the group of the update-loop of the controller.
    /// </remarks>
    internal int Index { get; }

    /// <summary>
    /// Gets the settings and services of the provider.
    /// </summary>
    protected WS281XControllerContext Context { get; }

    #endregion

    #region Constructors

    protected WS281XController(WS281XDeviceDefinition definition, int index, WS281XControllerContext context)
    {
        this.Definition = definition;
        this.Index = index;
        this.Context = context;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the channels of the controller, connecting it first if it is not connected.
    /// </summary>
    /// <param name="cancellationToken">The token to cancel the operation.</param>
    /// <returns>The channels with at least one LED and if the controller was connected by this call.</returns>
    /// <exception cref="Exception">The controller is not reachable.</exception>
    internal abstract ValueTask<WS281XScan> ScanAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Creates the update-queue of the specified channel.
    /// </summary>
    /// <param name="loop">The update-loop of the controller.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="ledCount">The number of LEDs on the channel.</param>
    /// <returns>The update-queue.</returns>
    internal abstract UpdateQueue<int> CreateQueue(DeviceUpdateLoop loop, int channel, int ledCount);

    /// <summary>
    /// Applies the settings the controller needs to its update-loop.
    /// </summary>
    /// <param name="loop">The update-loop of the controller.</param>
    internal virtual void ConfigureLoop(DeviceUpdateLoop loop) { }

    /// <summary>
    /// Called on the update-loop after a pass that wrote at least one channel, a heartbeat counts.
    /// </summary>
    /// <returns>The result for the channels written in the pass.</returns>
    internal virtual UpdateResult OnUpdatePassCompleted() => UpdateResult.Ok;

    /// <summary>
    /// Turns the LEDs off and closes the connection.
    /// </summary>
    /// <remarks>
    /// It is called when the provider stops, after its devices are disposed.
    /// </remarks>
    internal abstract ValueTask DisconnectAsync();

    #endregion
}

/// <summary>
/// Represents a channel of a controller.
/// </summary>
/// <param name="Channel">The channel.</param>
/// <param name="LedCount">The number of LEDs on the channel.</param>
internal readonly record struct WS281XChannel(int Channel, int LedCount);

/// <summary>
/// Represents the result of <see cref="WS281XController.ScanAsync"/>.
/// </summary>
/// <param name="Channels">The channels with at least one LED.</param>
/// <param name="IsNewConnection"><c>true</c> if the controller was connected by the scan, so it lost what it showed before.</param>
internal readonly record struct WS281XScan(ImmutableArray<WS281XChannel> Channels, bool IsNewConnection);

/// <summary>
/// Represents a function opening a serial port.
/// </summary>
/// <param name="port">The name of the port.</param>
/// <param name="baudRate">The baud rate.</param>
/// <param name="timeout">The read and write timeout.</param>
/// <returns>The open connection.</returns>
internal delegate ISerialConnection SerialConnector(string port, int baudRate, TimeSpan timeout);

/// <summary>
/// Represents the settings and services of a <see cref="WS281XDeviceProvider"/> its controllers use.
/// </summary>
/// <param name="Provider">The name of the provider.</param>
/// <param name="Logger">The logger of the provider.</param>
/// <param name="ConnectTimeout">The time a serial controller may take to answer after its port was opened.</param>
/// <param name="RequestTimeout">The time a controller may take to answer a request.</param>
/// <param name="SerialConnector">The function opening serial ports.</param>
/// <param name="ConnectionLost">Called when a controller lost its connection, so it is scanned again. It must not block.</param>
// ReSharper disable once InconsistentNaming
internal sealed record WS281XControllerContext(string Provider, ILogger Logger, TimeSpan ConnectTimeout, TimeSpan RequestTimeout, SerialConnector SerialConnector, Action ConnectionLost);
