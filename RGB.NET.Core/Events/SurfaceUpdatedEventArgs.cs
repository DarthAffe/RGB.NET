using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the information supplied with the <see cref="RGBSurface.Updated"/>-event, raised after the devices were committed.
/// </summary>
/// <remarks>
/// The args are reused for every frame, so they are only valid during the handler.
/// </remarks>
public sealed class SurfaceUpdatedEventArgs : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// Gets the trigger that requested the frame, or <c>null</c> if it was requested by <see cref="RGBSurface.Update"/>.
    /// </summary>
    public IUpdateTrigger? Trigger { get; private set; }

    /// <summary>
    /// Gets the options of the frame.
    /// </summary>
    public UpdateFlags Flags { get; private set; }

    /// <summary>
    /// Gets the timing of the frame.
    /// </summary>
    public FrameTime Time { get; private set; }

    #endregion

    #region Constructors

    internal SurfaceUpdatedEventArgs()
    { }

    #endregion

    #region Methods

    internal void Set(IUpdateTrigger? trigger, UpdateFlags flags, FrameTime time)
    {
        Trigger = trigger;
        Flags = flags;
        Time = time;
    }

    #endregion
}
