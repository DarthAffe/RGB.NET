using System.IO;

namespace RGB.NET.Devices.WS281X;

/// <inheritdoc />
/// <summary>
/// Represents the error thrown if a controller runs a sketch that speaks an older protocol than the provider.
/// </summary>
internal sealed class OutdatedFirmwareException : IOException
{
    #region Properties & Fields

    /// <summary>
    /// Gets the version of the protocol the controller speaks.
    /// </summary>
    internal int ProtocolVersion { get; }

    #endregion

    #region Constructors

    internal OutdatedFirmwareException(int protocolVersion)
        : base($"The controller speaks protocol v{protocolVersion}.")
    {
        this.ProtocolVersion = protocolVersion;
    }

    #endregion
}
