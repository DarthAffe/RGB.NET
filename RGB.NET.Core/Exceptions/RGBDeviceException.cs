using System;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents an exception thrown by a provider or one of its devices.
/// </summary>
public class RGBDeviceException : Exception
{
    #region Properties & Fields

    /// <summary>
    /// Gets the kind of problem the exception is reported as, if the thrower knows it.
    /// </summary>
    /// <remarks>
    /// If it is <c>null</c> the kind is guessed from the inner exception.
    /// </remarks>
    public ProviderProblemKind? Kind { get; init; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RGBDeviceException" /> class.
    /// </summary>
    /// <param name="message">The message which describes the reason of throwing this exception.</param>
    /// <param name="innerException">Optional inner exception, which lead to this exception.</param>
    public RGBDeviceException(string message, Exception? innerException = null)
        : base(message, innerException)
    { }

    #endregion
}
