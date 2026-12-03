using System.IO;

namespace RGB.NET.Devices.DynamicLighting;

/// <inheritdoc />
/// <summary>
/// Represents an error the Dynamic Lighting proxy answered a request with.
/// </summary>
public sealed class DynamicLightingProxyException : IOException
{
    #region Properties & Fields

    /// <summary>
    /// Gets the code of the error, like "claimed" or "unsupportedProtocol".
    /// </summary>
    public string Code { get; }

    /// <summary>
    /// Gets the name of the client that owns the device, if the error is about a device another client claimed.
    /// </summary>
    public string? Owner { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DynamicLightingProxyException"/> class.
    /// </summary>
    /// <param name="code">The code of the error.</param>
    /// <param name="message">The text of the error.</param>
    /// <param name="owner">The name of the client owning the device the error is about.</param>
    public DynamicLightingProxyException(string code, string message, string? owner = null)
        : base($"The Dynamic Lighting proxy refused the request: {message} (ErrorCode: {code})")
    {
        this.Code = code;
        this.Owner = owner;
    }

    #endregion
}
