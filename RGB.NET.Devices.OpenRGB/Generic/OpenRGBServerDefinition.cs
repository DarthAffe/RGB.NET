using System;
using RGB.NET.Core;

namespace RGB.NET.Devices.OpenRGB;

/// <summary>
/// Represents the configuration of an OpenRGB server.
/// </summary>
/// <param name="host">The host name or IP address of the server.</param>
/// <param name="port">The port of the SDK server.</param>
/// <param name="key">The key the server is known by in the ids of its devices. If <c>null</c> it is "{host}:{port}".</param>
public sealed class OpenRGBServerDefinition(string host, int port = OpenRGBDeviceProviderOptions.DEFAULT_PORT, string? key = null)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the host name or IP address of the server.
    /// </summary>
    public string Host { get; } = host;

    /// <summary>
    /// Gets the port of the SDK server.
    /// </summary>
    public int Port { get; } = port;

    /// <summary>
    /// Gets the key the server is known by in the ids of its devices.
    /// </summary>
    /// <remarks>
    /// It is "{host}:{port}" if none is set. Set one to keep the ids of the devices if the server moves to another address.
    /// </remarks>
    public string Key { get; } = key ?? $"{host}:{port}";

    #endregion

    #region Methods

    internal OptionsProblem? GetProblem()
    {
        if (string.IsNullOrWhiteSpace(Host)) return new OptionsProblem(this, nameof(Host), $"The {nameof(Host)} of a server cannot be empty.");
        if ((Port <= 0) || (Port > ushort.MaxValue)) return new OptionsProblem(this, nameof(Port), $"The {nameof(Port)} of the server at '{Host}' needs to be between 1 and {ushort.MaxValue}.");
        if (string.IsNullOrWhiteSpace(Key) || Key.AsSpan().ContainsAnyInRange('\u0000', '\u001F') || Key.AsSpan().ContainsAnyInRange('\u007F', '\u009F')) return new OptionsProblem(this, nameof(Key), $"The {nameof(Key)} of the server at '{Host}' cannot be empty or contain control characters.");

        return null;
    }

    #endregion
}
