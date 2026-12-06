using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <summary>
/// Represents a generic RGB-device.
/// </summary>
/// <remarks>
/// The interface has internal members, so it is only implemented by devices derived from <see cref="RGBDevice{TDeviceInfo,TKey}"/>.
/// Devices are owned and disposed by their provider.
/// </remarks>
public interface IRGBDevice : INotifyPropertyChanged
{
    #region Properties

    /// <summary>
    /// Gets the device as the <see cref="RGBDevice"/> it is.
    /// </summary>
    internal RGBDevice Implementation { get; }

    /// <summary>
    /// Gets the stable id of the device.
    /// </summary>
    /// <remarks>
    /// Use it to persist settings and layouts.
    /// </remarks>
    DeviceId Id { get; }

    /// <summary>
    /// Gets generic information about the <see cref="IRGBDevice"/>.
    /// </summary>
    IRGBDeviceInfo DeviceInfo { get; }

    /// <summary>
    /// Gets the provider owning this device.
    /// </summary>
    IRGBDeviceProvider Provider { get; }

    /// <summary>
    /// Gets the surface this device is attached to.
    /// </summary>
    /// <remarks>
    /// A change is notified on the thread attaching or detaching the device, before <see cref="RGBSurface.DevicesChanged"/>.
    /// </remarks>
    RGBSurface? Surface { get; }

    /// <summary>
    /// Gets the connection state of the device.
    /// </summary>
    DeviceConnectionState ConnectionState { get; }

    /// <summary>
    /// Gets the LEDs of the device in slot order.
    /// </summary>
    LedCollection Leds { get; }

    /// <summary>
    /// Gets the color corrections applied to this device.
    /// </summary>
    ColorCorrectionCollection ColorCorrections { get; }

    /// <summary>
    /// Gets or sets the minimum time between two writes to this device.
    /// </summary>
    /// <remarks>
    /// <c>null</c> uses the limit of the provider.
    /// The limit of the provider can only be made longer.
    /// </remarks>
    TimeSpan? MinUpdateInterval { get; set; }

    /// <summary>
    /// Gets or sets some custom metadata of this device.
    /// </summary>
    object? LayoutMetadata { get; set; }

    /// <summary>
    /// Gets or sets the location of the device on the surface.
    /// </summary>
    Point Location { get; set; }

    /// <summary>
    /// Gets or sets the size of the device.
    /// </summary>
    Size Size { get; set; }

    /// <summary>
    /// Gets or sets the scale of the device.
    /// </summary>
    Scale Scale { get; set; }

    /// <summary>
    /// Gets or sets the rotation of the device.
    /// </summary>
    Rotation Rotation { get; set; }

    /// <summary>
    /// Gets the actual location of the device.
    /// </summary>
    /// <remarks>
    /// It is the same as the <see cref="Location"/>. <see cref="Scale"/> and <see cref="Rotation"/> only change the <see cref="ActualSize"/> and the <see cref="Boundary"/>.
    /// </remarks>
    Point ActualLocation { get; }

    /// <summary>
    /// Gets the actual <see cref="Size"/> of the device.
    /// </summary>
    /// <remarks>
    /// This includes the <see cref="Scale"/>.
    /// </remarks>
    Size ActualSize { get; }

    /// <summary>
    /// Gets a rectangle containing the whole device.
    /// </summary>
    /// <remarks>
    /// This includes <see cref="Location"/>, <see cref="Size"/>, <see cref="Scale"/> and <see cref="Rotation"/>.
    /// </remarks>
    Rectangle Boundary { get; }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when the <see cref="ConnectionState"/> changed.
    /// </summary>
    /// <remarks>
    /// It is raised on an internal thread of the provider or on the thread calling one of its methods, and is not posted to the <see cref="SurfaceOptions.EventContext"/>.
    /// </remarks>
    event EventHandler<DeviceConnectionChangedEventArgs>? ConnectionChanged;

    /// <summary>
    /// Occurs once after <see cref="ConfigureLeds"/> added or removed LEDs.
    /// </summary>
    /// <remarks>
    /// LEDs that were only placed again report it through their own property notifications.
    /// It is raised on the thread calling <see cref="ConfigureLeds"/>, which is an internal thread of the provider while it sets up the device, and is not posted to the <see cref="SurfaceOptions.EventContext"/>.
    /// </remarks>
    event EventHandler<LedsChangedEventArgs>? LedsChanged;

    /// <summary>
    /// Occurs on the frame thread after each commit of this device.
    /// </summary>
    /// <remarks>
    /// The args contain the colors handed to the update-queue.
    /// The args point to the buffers of the device, so they can only be used during the handler.
    /// A failing handler is logged by the surface and does not stop the other handlers or the frame.
    /// </remarks>
    event DeviceFrameCommittedHandler? FrameCommitted;

    #endregion

    #region Methods

    /// <summary>
    /// Sets the colors of all LEDs for the next update, one color per slot.
    /// </summary>
    /// <remarks>
    /// Call it from the frame thread, for example in a renderer or <see cref="RGBSurface.Updating"/>, or between frames. The latest write wins.
    /// With <see cref="SurfaceOptions.ClearAfterCommit"/> the colors are reset to <see cref="Color.Transparent"/> after every commit of the device.
    /// </remarks>
    /// <param name="colors">The colors in slot order. The length has to match the number of LEDs.</param>
    void Submit(ReadOnlySpan<Color> colors);

    /// <summary>
    /// Sends all LEDs with the next update, not only the changed ones.
    /// </summary>
    void RequestFlush();

    /// <summary>
    /// Gets the key the provider addresses the specified LED with, like the id of the LED in the SDK.
    /// </summary>
    /// <remarks>
    /// It is boxed and meant to be shown, for example to find out how a device maps its LEDs.
    /// </remarks>
    /// <param name="id">The id of the LED.</param>
    /// <param name="key">The key if the LED is sent to the device.</param>
    /// <returns><c>true</c> if the LED is sent to the device; <c>false</c> if it only exists for placement or the device does not know it.</returns>
    bool TryGetHardwareKey(LedId id, [NotNullWhen(true)] out object? key);

    /// <summary>
    /// Adds, removes or re-places LEDs in one step.
    /// </summary>
    /// <remarks>
    /// LEDs that stay keep their identity, but might get a new <see cref="Led.Index"/>.
    /// Adding or removing LEDs gives every LED a new slot and sends all of them with the next update.
    /// If LEDs are only placed again, they keep their slots and nothing is sent again.
    /// </remarks>
    /// <param name="configure">The action configuring the LEDs.</param>
    /// <exception cref="InvalidOperationException">It is called from inside another <see cref="ConfigureLeds"/> of the same device.</exception>
    void ConfigureLeds(Action<LedCollection.Builder> configure);

    #endregion
}

/// <inheritdoc />
/// <summary>
/// Represents a generic RGB-device with a known device-info type.
/// </summary>
public interface IRGBDevice<out TDeviceInfo> : IRGBDevice
    where TDeviceInfo : IRGBDeviceInfo
{
    /// <summary>
    /// Gets generic information about the <see cref="IRGBDevice"/>.
    /// </summary>
    new TDeviceInfo DeviceInfo { get; }
}
