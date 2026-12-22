[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for [Nanoleaf](https://nanoleaf.me/)-devices.

## Usage
This provider does not load anything by default and requires the devices to be configured in the options.

Every device needs an auth token. To get one, hold the power button of the device for 5 to 7 seconds until the LEDs flash, then request it within 30 seconds.
Skylight has no button, its pairing is started in the Nanoleaf app with "Connect to API" in the settings of the device.

```csharp
string authToken = await NanoleafAuthorization.RequestTokenAsync("192.168.0.42");
```

The token stays valid until it is deleted with `NanoleafAuthorization.DeleteTokenAsync` or the device is reset, so store it with the address.

```csharp
NanoleafDeviceProviderOptions options = new()
{
    DeviceDefinitions = [new NanoleafDeviceDefinition("192.168.0.42", authToken)]
};

await surface.AddProviderAsync(new NanoleafDeviceProvider(options));
```

You can also override the manufacturer and device model in the definition.

The devices are checked every `DeviceWatchOptions.PollInterval`, devices that are switched off are disconnected and connected again once they answer.  
Devices are identified by their serial number, so a device configured twice, for example by name and by IP, is only loaded once.

Every lit panel is a LED, `LedId.Custom1` is the panel with the lowest id. The LEDs are placed as the panels are shown in the Nanoleaf app, including its rotation of the layout, and have the outline of their panel.  
A device whose panels are added, removed or moved is replaced by a new device.

# Required SDK
This provider does not require an additional SDK.

The colors are streamed through the external control of the [Open API](https://nanoleaf.atlassian.net/wiki/spaces/nlapid/pages/2789310530/Light+Panels+Open+API+Documentation), version 2, to UDP port 60222 or the port the device names.  
The Open API allows no more than 10 frames per second, so the colors are sent at most every 100 ms. The panels fade to every new color within 100 ms.

When the provider takes the control, devices that are off are switched on.  
If the external control cannot be started, it is tried again with the next poll, or with the delays of `DeviceWatchOptions.ReconnectRetry` if the devices are not watched.  
When the provider releases the control or stops, every device shows the effect or color it showed before again and is switched off if it was off. Effects shown from the app without saving them cannot be selected again, those devices keep the last colors.  
If an effect or color is picked in the Nanoleaf app while the provider streams, the provider takes the control back with the next poll. The effect is shown again when the provider releases the control or stops. To hand over the devices, use `ReleaseControlAsync`.  
Effects shown from the app without saving them are not recognized, those devices show the effect until the provider releases and resumes the control.

# Automatic device discovery
Due to the requirement of an additional dependency and the requirement to pair every device anyway automatic discovery is not part of the provider.

Nanoleaf-devices announce themselves as `_nanoleafapi._tcp` service. Using the nuget `Tmds.MDns` you can use the following helper to find the addresses for the definitions:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tmds.MDns;

public static class NanoleafDiscoveryHelper
{
    /// <summary>
    /// Searches for Nanoleaf devices and returns the addresses of the devices found.
    /// </summary>
    /// <param name="waitFor">The time the discovery is waiting for responses. Choose this as short as possible as the method is blocking.</param>
    /// <param name="maxDevices">The maximum amount of devices that are expected in the network. The discovery will stop early if the given amount of devices is found.</param>
    /// <returns>A list of addresses with the port of the Open API.</returns>
    public static IReadOnlyList<string> DiscoverDevices(int waitFor = 500, int maxDevices = -1)
    {
        List<string> addresses = [];
        using ManualResetEventSlim waitEvent = new(false);

        int devicesToDetect = maxDevices <= 0 ? int.MaxValue : maxDevices;

        ServiceBrowser mdns = new();
        mdns.ServiceAdded += OnServiceAdded;
        mdns.StartBrowse("_nanoleafapi._tcp");

        waitEvent.Wait(TimeSpan.FromMilliseconds(waitFor));

        mdns.StopBrowse();
        mdns.ServiceAdded -= OnServiceAdded;

        lock (addresses)
            return [.. addresses];

        void OnServiceAdded(object? sender, ServiceAnnouncementEventArgs args)
        {
            string? address = args.Announcement.Addresses.FirstOrDefault(x => x.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.ToString();
            if (string.IsNullOrWhiteSpace(address)) return;

            address = $"{address}:{args.Announcement.Port}";
            lock (addresses)
            {
                if (addresses.Contains(address)) return;

                addresses.Add(address);
                if (--devicesToDetect <= 0)
                    waitEvent.Set();
            }
        }
    }
}
```
