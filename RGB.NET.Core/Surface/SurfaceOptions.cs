using System;
using System.Threading;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options of a <see cref="RGBSurface"/>. They are read once when the surface is created.
/// </summary>
public sealed class SurfaceOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating if every LED is set to <see cref="Color.Transparent"/> before the renderers run.
    /// By default the colors are kept between frames.
    /// </summary>
    public bool ClearBeforeRender { get; set; }

    /// <summary>
    /// Gets or sets the context <see cref="RGBSurface.DevicesChanged"/> and <see cref="RGBSurface.LayoutChanged"/> are posted to, for example the one of the UI thread.
    /// If <c>null</c> they are raised on the thread that made the change. The frame events are never posted.
    /// </summary>
    /// <remarks>
    /// Only these two events of the surface are posted. Events of providers, devices and LEDs are raised on the thread making the change.
    /// </remarks>
    public SynchronizationContext? EventContext { get; set; }

    /// <summary>
    /// Gets or sets the time provider used for the frame timing and the surface-owned trigger.
    /// </summary>
    public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    #endregion
}
