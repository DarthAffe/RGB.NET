[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for [WLED](https://kno.wled.ge/)-devices.

## Usage
This provider does not load anything by default and requires the devices to be configured in the options.

```csharp
WledDeviceProviderOptions options = new()
{
    DeviceDefinitions = [new WledDeviceDefinition("wled-desk.local"), new WledDeviceDefinition("192.168.0.42")]
};

await surface.AddProviderAsync(new WledDeviceProvider(options));
```

You can also override the manufacturer and device model in the definition.

The devices are checked every `DeviceWatchOptions.PollInterval`, devices that are switched off are disconnected and connected again once they answer.  
Devices are identified by their MAC address, so a device configured twice, for example by name and by IP, is only loaded once.  
Up to 2048 LEDs per device are supported.  
A device set up as 2D matrix in WLED (Settings → 2D Configuration) is a LED matrix, its LEDs are laid out row by row in the size WLED reports and the LEDs after the matrix in a row below it.

# Required SDK
This provider does not require an additional SDK.

The colors are sent as [DDP](http://www.3waylabs.com/ddp/) to UDP port 4048, which WLED 0.11.0 and newer receive without any setting. Older devices are skipped with a warning.  
WLED shows its own effects again once its realtime timeout passed after the provider stops sending, for example after it's stopped or released the control. The timeout is set in Settings → Sync Interfaces → Realtime → Timeout, 2500 ms by default. Keep it above 1000 ms, the provider repeats unchanged colors every second.

# Automatic device discovery
Due to the requirement of an additional dependency and the requirement to be able to configure devices manually anyway automatic discovery is not part of the provider.

WLED announces itself as `_wled._tcp` service. Using the nuget `Tmds.MDns` you can use the following helper to find the addresses for the definitions:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tmds.MDns;

public static class WledDiscoveryHelper
{
    /// <summary>
    /// Searches for WLED devices and returns the addresses of the devices found.
    /// </summary>
    /// <param name="waitFor">The time the discovery is waiting for responses. Choose this as short as possible as the method is blocking.</param>
    /// <param name="maxDevices">The maximum amount of devices that are expected in the network. The discovery will stop early if the given amount of devices is found.</param>
    /// <returns>A list of addresses.</returns>
    public static IReadOnlyList<string> DiscoverDevices(int waitFor = 500, int maxDevices = -1)
    {
        List<string> addresses = [];
        using ManualResetEventSlim waitEvent = new(false);

        int devicesToDetect = maxDevices <= 0 ? int.MaxValue : maxDevices;

        ServiceBrowser mdns = new();
        mdns.ServiceAdded += OnServiceAdded;
        mdns.StartBrowse("_wled._tcp");

        waitEvent.Wait(TimeSpan.FromMilliseconds(waitFor));

        mdns.StopBrowse();
        mdns.ServiceAdded -= OnServiceAdded;

        lock (addresses)
            return [.. addresses];

        void OnServiceAdded(object? sender, ServiceAnnouncementEventArgs args)
        {
            string? address = args.Announcement.Addresses.FirstOrDefault(x => x.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.ToString();
            if (string.IsNullOrWhiteSpace(address)) return;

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
