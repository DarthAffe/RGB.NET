using System.Collections.Immutable;

namespace RGB.NET.Devices.Novation;

/// <summary>
/// Represents the MIDI output ports of the system.
/// </summary>
internal interface IMidiOutputPorts
{
    /// <summary>
    /// Gets the names of the output ports.
    /// </summary>
    /// <remarks>
    /// The index of a name is the index of the port.
    /// </remarks>
    /// <returns>The names of the ports.</returns>
    ImmutableArray<string> GetNames();

    /// <summary>
    /// Gets the path of the device interface the specified port belongs to.
    /// </summary>
    /// <remarks>
    /// Ports of the same device can share it.
    /// </remarks>
    /// <param name="index">The index of the port.</param>
    /// <returns>The path, <c>null</c> if the driver does not report it.</returns>
    string? GetInterfacePath(int index);

    /// <summary>
    /// Opens the specified port.
    /// </summary>
    /// <param name="index">The index of the port.</param>
    /// <param name="name">The name the port has to have, so a port that moved to another index is not opened.</param>
    /// <returns>The opened port.</returns>
    /// <exception cref="RGB.NET.Core.RGBDeviceException">The port is not there anymore or cannot be opened, for example because another application uses it.</exception>
    IMidiOutput Open(int index, string name);
}
