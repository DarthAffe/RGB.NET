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
    /// Gets or sets a bool indicating whether translucent colors are composited over black or over transparent.
    /// </summary>
    /// <remarks>
    /// Over black, the red, green and blue of a color are multiplied by its alpha, so a transparent color turns the LED off.
    /// Over transparent, a color with an alpha above 0 is sent with its red, green and blue as they are. A transparent color does not drive the LED:
    /// nothing is sent and <see cref="Led.Output"/> keeps its last value. LEDs nothing ever drove are not sent by flushes either, so they keep what the device or its vendor software shows.
    /// Devices whose protocol always sends whole frames, like LED strips, still send LEDs that are not driven, with their last output, which is black until they were driven.
    /// A fade to transparent does not dim the LED, it stops at its last visible color. With <see cref="ClearAfterCommit"/>, LEDs nothing draws on keep their last color instead of turning off.
    /// Default is <c>true</c>.
    /// </remarks>
    public bool CompositeOverBlack { get; set; } = true;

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
