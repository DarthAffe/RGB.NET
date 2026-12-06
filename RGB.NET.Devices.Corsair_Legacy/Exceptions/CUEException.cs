// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable MemberCanBePrivate.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc />
/// <summary>
/// Represents an exception thrown by the CUE.
/// </summary>
public sealed class CUEException : RGBDeviceException
{
    #region Properties & Fields

    /// <summary>
    /// Gets the <see cref="CorsairError" /> provided by CUE.
    /// </summary>
    public CorsairError Error { get; }

    #endregion

    #region Constructors

    /// <inheritdoc />
    /// <summary>
    /// Initializes a new instance of the <see cref="CUEException" /> class.
    /// </summary>
    /// <param name="error">The <see cref="CorsairError" /> provided by CUE, which leads to this exception.</param>
    public CUEException(CorsairError error)
        : this(error, "The CUE-SDK returned an error.")
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="CUEException" /> class.
    /// </summary>
    /// <param name="error">The <see cref="CorsairError" /> provided by CUE, which leads to this exception.</param>
    /// <param name="message">The message which describes what failed.</param>
    public CUEException(CorsairError error, string message)
        : base($"{message} (ErrorCode: {error})")
    {
        this.Error = error;
        this.Kind = error switch
        {
            CorsairError.ServerNotFound => ProviderProblemKind.ServiceUnavailable,
            CorsairError.NoControl => ProviderProblemKind.AccessDenied,
            _ => ProviderProblemKind.Other
        };
    }

    #endregion
}
