using System;
using RGB.NET.Core;

namespace RGB.NET.Devices.WS281X;

/// <summary>
/// Represents the configuration of a WS281X-controller.
/// </summary>
/// <remarks>
/// The controllers run one of the sketches of this package, see <see cref="Arduino.ArduinoWS281XDeviceDefinition"/>.
/// </remarks>
// ReSharper disable once InconsistentNaming
public abstract class WS281XDeviceDefinition
{
    #region Properties & Fields

    /// <summary>
    /// Gets the manufacturer the devices are shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the default of the controller is used.
    /// </remarks>
    public string? Manufacturer { get; init; }

    /// <summary>
    /// Gets the model the devices are shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the default of the controller is used.
    /// </remarks>
    public string? Model { get; init; }

    /// <summary>
    /// Gets the serial port of the controller.
    /// </summary>
    internal abstract string Address { get; }

    /// <summary>
    /// Gets the normalized address the hardware keys of the devices start with.
    /// </summary>
    /// <remarks>
    /// A serial port has a key like "port:COM3".
    /// Two definitions with the same key would use the same controller.
    /// </remarks>
    internal abstract string ConnectionKey { get; }

    internal abstract string DefaultManufacturer { get; }
    internal abstract string DefaultModel { get; }

    #endregion

    #region Constructors

    private protected WS281XDeviceDefinition() { }

    #endregion

    #region Methods

    /// <summary>
    /// Checks the configuration.
    /// </summary>
    /// <returns>The first problem of the configuration or <c>null</c> if it is valid.</returns>
    internal abstract OptionsProblem? GetProblem();

    /// <summary>
    /// Creates the controller a provider uses to talk to the configured hardware.
    /// </summary>
    /// <param name="index">The index of the definition, it is also the group of the update-loop of the controller.</param>
    /// <param name="context">The settings and services of the provider.</param>
    /// <returns>The controller.</returns>
    internal abstract WS281XController CreateController(int index, WS281XControllerContext context);

    /// <summary>
    /// Gets the normalized key of the specified serial port.
    /// </summary>
    /// <remarks>
    /// Ports are case-insensitive on Windows only.
    /// </remarks>
    private protected static string GetSerialConnectionKey(string port) => $"port:{(OperatingSystem.IsWindows() ? port.ToUpperInvariant() : port)}";

    #endregion
}
