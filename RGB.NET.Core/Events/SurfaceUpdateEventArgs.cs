namespace RGB.NET.Core;

/// <summary>
/// Represents the information supplied with the <see cref="RGBSurface.Updating"/>- and <see cref="RGBSurface.Updated"/>-events.
/// </summary>
/// <param name="Trigger">The trigger that requested the frame, or <c>null</c> if it was requested by <see cref="RGBSurface.Update"/>.</param>
/// <param name="Flags">The options of the frame.</param>
/// <param name="Time">The timing of the frame.</param>
public readonly record struct SurfaceUpdateEventArgs(IUpdateTrigger? Trigger, UpdateFlags Flags, FrameTime Time);
