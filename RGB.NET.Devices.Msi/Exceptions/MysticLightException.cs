// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable MemberCanBePrivate.Global

using RGB.NET.Core;
using RGB.NET.Devices.Msi.Native;

namespace RGB.NET.Devices.Msi.Exceptions;

/// <inheritdoc />
/// <summary>
/// Represents an exception thrown by the MysticLight-SDK.
/// </summary>
public sealed class MysticLightException : RGBDeviceException
{
    #region Properties & Fields

    /// <summary>
    /// Gets the raw error code provided by the SDK.
    /// </summary>
    public int ErrorCode { get; }

    /// <summary>
    /// Gets the text-description the <see cref="ErrorCode"/> resolves too.
    /// </summary>
    public string Description { get; }

    #endregion

    #region Constructors

    /// <inheritdoc />
    /// <summary>
    /// Initializes a new instance of the <see cref="MysticLightException" /> class.
    /// </summary>
    /// <param name="errorCode">The raw error code provided by the SDK.</param>
    /// <param name="description">The text-description of the error.</param>
    public MysticLightException(int errorCode, string description)
        : this(errorCode, description, "The MSI-SDK returned an error.")
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="MysticLightException" /> class.
    /// </summary>
    /// <param name="errorCode">The raw error code provided by the SDK.</param>
    /// <param name="description">The text-description of the error.</param>
    /// <param name="message">The message which describes what failed.</param>
    public MysticLightException(int errorCode, string description, string message)
        : base($"{message} (ErrorCode: {errorCode}, {description})")
    {
        this.ErrorCode = errorCode;
        this.Description = description;

        // The other codes do not tell what is wrong
        this.Kind = errorCode == _MsiSDK.MLAPI_TIMEOUT ? ProviderProblemKind.Timeout : ProviderProblemKind.Other;
    }

    #endregion
}
