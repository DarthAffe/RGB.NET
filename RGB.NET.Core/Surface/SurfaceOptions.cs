using System;
using System.Threading;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options of a <see cref="RGBSurface"/>.
/// </summary>
/// <remarks>
/// They are read once when the surface is created.
/// </remarks>
public sealed class SurfaceOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating whether the LEDs of a device are set to <see cref="Color.Transparent"/> right after the device was committed.
    /// </summary>
    /// <remarks>
    /// This turns off LEDs nothing draws on in the next frame.
    /// It happens before <see cref="RGBSurface.Updated"/>, so colors set there or between frames with <see cref="IRGBDevice.Submit"/> are used by the next frame.
    /// Frames with <see cref="UpdateFlags.SkipCommit"/> clear nothing. Set it to <c>false</c> to keep the colors between frames.
    /// Default is <c>true</c>.
    /// </remarks>
    public bool ClearAfterCommit { get; set; } = true;

    /// <summary>
    /// Gets or sets the context <see cref="RGBSurface.DevicesChanged"/> and <see cref="RGBSurface.LayoutChanged"/> are posted to.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> they are raised on the thread that made the change. The frame events are never posted.
    /// Only these two events of the surface are posted. Events of providers, devices and LEDs are raised on the thread making the change.
    /// </remarks>
    public SynchronizationContext? EventContext { get; set; }

    /// <summary>
    /// Gets or sets the time provider used for the frame timing and the surface-owned trigger.
    /// </summary>
    public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    #endregion
}
