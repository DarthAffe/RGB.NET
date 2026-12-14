using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Rendering;

namespace RGB.NET.Samples.Worker;

/// <summary>
/// Draws a moving rainbow over all devices of the surface and logs the devices coming and going.
/// </summary>
/// <param name="surface">The surface from the container.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RainbowService(RGBSurface surface, ILogger<RainbowService> logger) : IHostedService
{
    #region Properties & Fields

    private SurfaceLedGroup? _group;

    #endregion

    #region Methods

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // The providers are started already, devices found later are reported through DevicesChanged
        // Subscribed first, a device attached in between can be logged twice, but is never missed
        surface.DevicesChanged += OnDevicesChanged;
        foreach (IRGBDevice device in surface.Devices)
            LogDeviceAdded(device.DeviceInfo.DeviceName, device.DeviceInfo.DeviceType, device.Leds.Count);

        surface.AlignDevices();

        RainbowGradient rainbow = new();
        rainbow.AddDecorator(new MoveGradientDecorator());
        _group = new SurfaceLedGroup(surface) { Brush = new TextureBrush(new ConicalGradientTexture(rainbow)) };

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        surface.DevicesChanged -= OnDevicesChanged;
        _group?.Detach();
        _group = null;

        return Task.CompletedTask;
    }

    private void OnDevicesChanged(object? sender, DevicesChangedEventArgs e)
    {
        foreach (IRGBDevice device in e.Removed)
            LogDeviceRemoved(device.DeviceInfo.DeviceName);

        foreach (IRGBDevice device in e.Added)
            LogDeviceAdded(device.DeviceInfo.DeviceName, device.DeviceInfo.DeviceType, device.Leds.Count);

        surface.AlignDevices();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "+ {Device} ({Type}, {LedCount} LEDs)")]
    private partial void LogDeviceAdded(string device, RGBDeviceType type, int ledCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "- {Device}")]
    private partial void LogDeviceRemoved(string device);

    #endregion
}
