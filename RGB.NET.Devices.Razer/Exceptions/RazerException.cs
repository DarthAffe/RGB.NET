// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable MemberCanBePrivate.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc />
/// <summary>
/// Represents an exception thrown by the Razer-SDK.
/// </summary>
public sealed class RazerException : RGBDeviceException
{
    #region Properties & Fields

    /// <summary>
    /// Gets the error code provided by the SDK.
    /// </summary>
    public RazerError ErrorCode { get; }

    #endregion

    #region Constructors

    /// <inheritdoc />
    /// <summary>
    /// Initializes a new instance of the <see cref="RazerException" /> class.
    /// </summary>
    /// <param name="errorCode">The error code provided by the SDK.</param>
    public RazerException(RazerError errorCode)
        : this(errorCode, "The Razer-SDK returned an error.")
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="RazerException" /> class.
    /// </summary>
    /// <param name="errorCode">The error code provided by the SDK.</param>
    /// <param name="message">The message which describes what failed.</param>
    public RazerException(RazerError errorCode, string message)
        : base($"{message} (ErrorCode: {errorCode})")
    {
        this.ErrorCode = errorCode;
        this.Kind = errorCode switch
        {
            RazerError.ServiceNotActive => ProviderProblemKind.ServiceUnavailable,
            RazerError.AccessDenied => ProviderProblemKind.AccessDenied,
            _ => ProviderProblemKind.Other
        };
    }

    #endregion
}