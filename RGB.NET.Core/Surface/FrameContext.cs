using System;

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
    /// The colors are transparent at the start of a frame, except the ones set since the last frame, unless <see cref="SurfaceOptions.ClearBeforeRender"/> is turned off to keep them between frames.
    /// The LEDs of the device can be changed by another thread at any time, use <see cref="GetColors(IRGBDevice, out LedCollection)"/> if the colors are matched to LEDs.
    /// </remarks>
    /// <param name="device">The device to get the colors of.</param>
    /// <returns>The colors to write to.</returns>
#pragma warning disable CA1822 // only valid while the frame runs, so it's on the context
    public Span<Color> GetColors(IRGBDevice device) => device.Implementation.Slots.Requested;

    /// <summary>
    /// Gets the requested colors of the specified device together with the LEDs they belong to, one color per LED in the same order.
    /// </summary>
    /// <remarks>
    /// The colors are transparent at the start of a frame, except the ones set since the last frame, unless <see cref="SurfaceOptions.ClearBeforeRender"/> is turned off to keep them between frames.
    /// Both are read from the same configuration, so they match even if <see cref="IRGBDevice.ConfigureLeds"/> runs on another thread.
    /// </remarks>
    /// <param name="device">The device to get the colors of.</param>
    /// <param name="leds">The LEDs the colors belong to.</param>
    /// <returns>The colors to write to.</returns>
    public Span<Color> GetColors(IRGBDevice device, out LedCollection leds)
    {
        SlotSet slots = device.Implementation.Slots;
        leds = slots.Leds;
        return slots.Requested;
    }
#pragma warning restore CA1822

    #endregion
}
