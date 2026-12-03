using System;

namespace RGB.NET.HID;

/// <inheritdoc />
/// <summary>
/// Represents an exception thrown if <see cref="HidDeviceDefinitions{TData}"/> cannot be loaded from JSON.
/// </summary>
public sealed class HidDefinitionException : Exception
{
    #region Properties & Fields

    /// <summary>
    /// Gets the error that caused this exception, including the source, line and position.
    /// </summary>
    public HidDefinitionError Error { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="HidDefinitionException"/> class.
    /// </summary>
    /// <param name="error">The error that caused this exception.</param>
    /// <param name="innerException">Optional inner exception, which lead to this exception.</param>
    public HidDefinitionException(HidDefinitionError error, Exception? innerException = null)
        : base(error.ToString(), innerException)
    {
        this.Error = error;
    }

    #endregion
}
