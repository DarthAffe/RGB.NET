using System;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents the information supplied with the <see cref="RGBSurface.RendererFailed"/>-event.
/// </summary>
public sealed class RendererFailedEventArgs : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// Gets the renderer that failed.
    /// </summary>
    public ISurfaceRenderer Renderer { get; }

    /// <summary>
    /// Gets the exception the renderer threw.
    /// </summary>
    public Exception Exception { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RendererFailedEventArgs"/> class.
    /// </summary>
    /// <param name="renderer">The renderer that failed.</param>
    /// <param name="exception">The exception the renderer threw.</param>
    public RendererFailedEventArgs(ISurfaceRenderer renderer, Exception exception)
    {
        this.Renderer = renderer;
        this.Exception = exception;
    }

    #endregion
}
