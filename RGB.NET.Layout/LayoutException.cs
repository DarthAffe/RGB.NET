using System;

namespace RGB.NET.Layout;

/// <inheritdoc />
/// <summary>
/// Represents an exception thrown if a <see cref="DeviceLayout"/> cannot be loaded.
/// </summary>
public sealed class LayoutException : Exception
{
    #region Properties & Fields

    /// <summary>
    /// Gets the error that caused this exception, including the source, line and position.
    /// </summary>
    public LayoutError Error { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LayoutException"/> class.
    /// </summary>
    /// <param name="error">The error that caused this exception.</param>
    /// <param name="innerException">Optional inner exception, which lead to this exception.</param>
    public LayoutException(LayoutError error, Exception? innerException = null)
        : base(error.ToString(), innerException)
    {
        this.Error = error;
    }

    #endregion
}
