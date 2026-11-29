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
```csharp
public sealed record MyDeviceDescriptor(DeviceId Id, string DevicePath, HidDeviceDefinition<MyDeviceData> Definition)
    : DeviceDescriptor(Id, Definition.DeviceType, "My Vendor", Definition.Model);

protected override IDeviceWatcher<MyDeviceDescriptor> CreateWatcher()
    => new HidDeviceWatcher<MyDeviceDescriptor, MyDeviceData>(DEFINITIONS,
                                                              (device, definition) => [new MyDeviceDescriptor(new DeviceId("MyProvider", device.GetSerialNumber()), device.DevicePath, definition)],
                                                              logger: Logger);
```
