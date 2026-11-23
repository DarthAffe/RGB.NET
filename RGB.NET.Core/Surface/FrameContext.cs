using System;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <summary>
/// Represents the frame an <see cref="ISurfaceRenderer"/> renders.
/// </summary>
/// <remarks>
/// It's only valid during <see cref="ISurfaceRenderer.Render"/>.
/// </remarks>
public readonly ref struct FrameContext
{
    #region Properties & Fields

    /// <summary>
    /// Gets the surface that is rendered.
    /// </summary>
    public RGBSurface Surface { get; }

    /// <summary>
    /// Gets the timing of this frame.
    /// </summary>
    public FrameTime Time { get; }

    /// <summary>
    /// Gets the options of this frame.
    /// </summary>
    public UpdateFlags Flags { get; }

    /// <summary>
    /// Gets the devices of this frame.
    /// </summary>
    public ReadOnlySpan<IRGBDevice> Devices { get; }

    #endregion

    #region Constructors

    internal FrameContext(RGBSurface surface, FrameTime time, UpdateFlags flags, ReadOnlySpan<IRGBDevice> devices)
    {
        this.Surface = surface;
        this.Time = time;
        this.Flags = flags;
        this.Devices = devices;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the requested colors of the specified device, one per slot in the order of <see cref="IRGBDevice.Leds"/>.
    /// </summary>
    /// <remarks>
    /// The colors are kept between frames unless <see cref="SurfaceOptions.ClearBeforeRender"/> is set.
    /// </remarks>
    /// <param name="device">The device to get the colors of.</param>
    /// <returns>The colors to write to.</returns>
    public Span<Color> GetColors(IRGBDevice device) => ((RGBDevice)device).Slots.Requested;

    #endregion
}
