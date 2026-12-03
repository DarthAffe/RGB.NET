using System;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents the information supplied with the <see cref="RGBSurface.LayoutChanged"/>-event.
/// </summary>
public sealed class SurfaceLayoutChangedEventArgs : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// Gets the <see cref="RGBSurface.LayoutVersion"/> after the change.
    /// </summary>
    public long LayoutVersion { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SurfaceLayoutChangedEventArgs"/> class.
    /// </summary>
    /// <param name="layoutVersion">The layout version after the change.</param>
    public SurfaceLayoutChangedEventArgs(long layoutVersion)
    {
        this.LayoutVersion = layoutVersion;
    }

    #endregion
}
