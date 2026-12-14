// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Offers some extensions and helper-methods for layout related things.
/// </summary>
public static class LayoutExtensions
{
    #region Methods

    /// <summary>
    /// Applies the layout to the device in one <see cref="IRGBDevice.ConfigureLeds"/> call.
    /// </summary>
    /// <remarks>
    /// Renderers see either the old or the new layout.
    /// For a keyboard the variant of its <see cref="IKeyboardDeviceInfo.Layout"/> is used.
    /// Sets the size of the device if the layout has one, the <see cref="IRGBDevice.LayoutMetadata"/> to <see cref="DeviceLayout.CustomData"/>
    /// and the placement, shape and <see cref="Led.LayoutMetadata"/> of every LED.
    /// LEDs whose id names no <see cref="LedId"/> are skipped. A LED listed twice gets the placement of its last entry.
    /// </remarks>
    /// <param name="layout">The layout to apply.</param>
    /// <param name="device">The device to apply the layout to.</param>
    /// <param name="options">The options used to apply the layout. By default LEDs are neither created nor removed.</param>
    public static void ApplyTo(this DeviceLayout layout, IRGBDevice device, LayoutApplyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(device);

        device.ConfigureLeds(leds => layout.ApplyTo(leds, options));
    }

    /// <summary>
    /// Applies the layout to the LEDs of a running <see cref="IRGBDevice.ConfigureLeds"/>.
    /// </summary>
    /// <remarks>
    /// Use it in the InitializeLeds of a device built from a layout.
    /// For a keyboard the variant of its <see cref="IKeyboardDeviceInfo.Layout"/> is used.
    /// Sets the size of the device if the layout has one, the <see cref="IRGBDevice.LayoutMetadata"/> to <see cref="DeviceLayout.CustomData"/>
    /// and the placement, shape and <see cref="Led.LayoutMetadata"/> of every LED.
    /// LEDs whose id names no <see cref="LedId"/> are skipped. A LED listed twice gets the placement of its last entry.
    /// Everything is set through the builder, so if the <see cref="IRGBDevice.ConfigureLeds"/> fails afterwards the device keeps all of it as it was.
    /// </remarks>
    /// <param name="layout">The layout to apply.</param>
    /// <param name="leds">The builder of the LEDs to apply the layout to.</param>
    /// <param name="options">The options used to apply the layout. By default LEDs are neither created nor removed.</param>
    public static void ApplyTo(this DeviceLayout layout, LedCollection.Builder leds, LayoutApplyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(leds);

        bool createMissingLeds = options?.CreateMissingLeds ?? false;
        bool removeExcessLeds = options?.RemoveExcessLeds ?? false;

        IRGBDevice device = leds.Device;
        if (device.DeviceInfo is IKeyboardDeviceInfo keyboard)
            layout = layout.GetVariant(keyboard.Layout);

        if ((layout.Width > 0) && (layout.Height > 0))
            leds.SetDeviceSize(new Size(layout.Width, layout.Height));
        leds.SetMetadata(layout.CustomData);

        HashSet<LedId>? layoutIds = removeExcessLeds ? [] : null;
        foreach (LedLayout ledLayout in layout.Leds)
        {
            LedId? id = ledLayout.LedId;
            if (id == null) continue;

            layoutIds?.Add(id.Value);

            Point location = new(ledLayout.X, ledLayout.Y);
            Size size = new(ledLayout.Width, ledLayout.Height);

            Led? led = leds[id.Value];
            if (led == null)
            {
                if (!createMissingLeds) continue;
                led = leds.Add(id.Value, location, size);
            }

            leds.Place(led, location, size, ledLayout.Shape, ledLayout.ShapeData);
            leds.SetMetadata(led, ledLayout.CustomData);
        }

        if (layoutIds == null) return;

        // Collected first, removing changes the LEDs of the builder
        List<LedId>? excess = null;
        foreach (Led led in leds.Leds)
            if (!layoutIds.Contains(led.Id))
                (excess ??= []).Add(led.Id);

        if (excess != null)
            foreach (LedId id in excess)
                leds.Remove(id);
    }

    /// <summary>
    /// Applies the layout the resolver finds for a device before the device is attached to the surface.
    /// </summary>
    /// <remarks>
    /// It is added to the <see cref="ProviderAttachOptions.DeviceAdding"/> that is already set.
    /// </remarks>
    /// <param name="options">The options of the provider.</param>
    /// <param name="resolver">The resolver finding the layouts.</param>
    /// <param name="apply">The options used to apply the layouts.</param>
    /// <returns>The options of the provider.</returns>
    public static ProviderAttachOptions UseLayouts(this ProviderAttachOptions options, ILayoutResolver resolver, LayoutApplyOptions? apply = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(resolver);

        options.DeviceAdding += device => resolver.Resolve(device)?.ApplyTo(device, apply);
        return options;
    }

    #endregion
}
