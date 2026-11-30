[RGB.NET](https://github.com/DarthAffe/RGB.NET) HID-Package.

Abstraction for device-providers that require HID-functionality.

## Device Definitions
The definitions only know what's needed to find a device. Everything else the provider needs, for example the led mapping, goes into the provider-specific data.
```csharp
// Whatever the provider needs to drive the device
public sealed record MyDeviceData(LedMapping<int> LedMapping, int ReportLength);

public static readonly HidDeviceDefinitions<MyDeviceData> DEFINITIONS = new(
[
    new(0x1234, 0x0001, RGBDeviceType.Keyboard, "Keyboard", new MyDeviceData(MyLedMappings.Keyboard, 64)),
    new(0x1234, 0x0002, RGBDeviceType.Mouse, "Mouse", new MyDeviceData(MyLedMappings.Mouse, 32))
]);
```

## Watching Devices
The watcher reports every connected device matching a definition and reports again whenever devices are plugged in or out.
A device is described once while it stays connected, so describing it can open it without other devices plugged in or out causing it again.
```csharp
public sealed record MyDeviceDescriptor(DeviceId Id, string DevicePath, HidDeviceDefinition<MyDeviceData> Definition)
    : DeviceDescriptor(Id, Definition.DeviceType, "My Vendor", Definition.Model);

protected override IDeviceWatcher<MyDeviceDescriptor> CreateWatcher()
    => new HidDeviceWatcher<MyDeviceDescriptor, MyDeviceData>(DEFINITIONS,
                                                              (device, definition) => [new MyDeviceDescriptor(new DeviceId("MyProvider", device.GetSerialNumber()), device.DevicePath, definition)],
                                                              logger: Logger);
```

## Watching Device Changes
Providers whose SDK or service finds the devices itself can let the system tell them when to look again, instead of polling.
The watcher enumerates after the USB, HID or serial devices of the system changed, when a snapshot is requested, for example from a device event of the SDK, and every `DeviceWatchOptions.FallbackPollInterval` in case something was missed.
```csharp
protected override IDeviceWatcher<MyDeviceDescriptor> CreateWatcher()
    => new DeviceChangeWatcher<MyDeviceDescriptor>(EnumerateAsync, Options.Watch.FallbackPollInterval, timeProvider: Options.TimeProvider);
```

## Detecting Unknown Devices
Devices of known vendors that aren't defined can be detected as well. Defined devices always use their definition.
A device is first detected by the HID LampArray (Windows Dynamic Lighting) it describes itself with, then by a rule of the provider, for example the range of its product id.
The name of the device is the product name it reports. Every detected device is logged once.
Virtual devices that vendor tools create for Dynamic Lighting are never reported, since they can't be matched to the hardware.
```csharp
HidDeviceDetection<MyDeviceData> detection = new([0x1234])
{
    Modes = HidDetectionModes.All,
    FromLampArray = (device, lampArray) => lampArray.Kind == LampArrayKind.Keyboard
                                               ? new(device.VendorId, device.ProductId, RGBDeviceType.Keyboard, device.ProductName ?? "Keyboard", new MyDeviceData(MyLedMappings.Keyboard, 64))
                                               : null, // left to the product id
    FromProductId = device => device.ProductId < 0x0100
                                  ? new(device.VendorId, device.ProductId, RGBDeviceType.Mouse, device.ProductName ?? "Mouse", new MyDeviceData(MyLedMappings.Mouse, 32))
                                  : null // skipped
};

new HidDeviceWatcher<MyDeviceDescriptor, MyDeviceData>(DEFINITIONS, describe, logger: Logger, detection: detection);
```
