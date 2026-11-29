// ReSharper disable MemberCanBePrivate.Global

using RGB.NET.Devices.Corsair.Native;

namespace RGB.NET.Devices.Corsair;

/// <summary>
/// Represents version information for the iCUE SDK.
/// </summary>
public sealed class CorsairSessionDetails
{
    #region Properties & Fields

    /// <summary>
    /// Gets the version of the SDK client.
    /// </summary>
    public string ClientVersion { get; }

    /// <summary>
    /// Gets the version of the SDK server.
    /// </summary>
    public string ServerVersion { get; }

    /// <summary>
    /// Gets the version of iCUE.
    /// </summary>
    public string ServerHostVersion { get; }

    #endregion

    #region Constructors

    internal CorsairSessionDetails(in _CorsairSessionDetails nativeDetails)
    {
        this.ClientVersion = nativeDetails.clientVersion.ToString();
        this.ServerVersion = nativeDetails.serverVersion.ToString();
        this.ServerHostVersion = nativeDetails.serverHostVersion.ToString();
    }

    #endregion
}
