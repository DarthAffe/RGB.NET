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

### Definitions as JSON
Definitions can also be loaded from JSON files, for example to add devices without a new release.  
Ids are integers or hex strings, comments and trailing commas are allowed. The vendor id can be given for all devices or per device.
```json
{
  "format": 1,
  "vendorId": "0x1234",
  "devices": [
    // the provider-specific data follows the model
    { "productId": "0x0001", "type": "Keyboard", "model": "Keyboard", "ledMapping": "Keyboard", "reportLength": 64 },
    { "productId": "0x0002", "type": "Mouse", "model": "Mouse", "ledMapping": { "Mouse1": 0, "Mouse2": 1 }, "reportLength": 32 }
  ]
}
```

`format` is optional, files of a newer format than this version of RGB.NET reads are an error. `$schema` is allowed for editors.

Everything besides the ids, type and model belongs to the provider, which reads it into its data.
A led mapping is either the name of one in code or maps the LED ids to the keys of the device. The LED ids ignore the case, the provider parses the keys.
```csharp
private static readonly Dictionary<string, LedMapping<int>> LED_MAPPINGS = new() { ["Keyboard"] = MyLedMappings.Keyboard, ["Mouse"] = MyLedMappings.Mouse };

private static MyDeviceData ReadData(HidDefinitionProperties properties)
    => new(properties.GetMapping("ledMapping", LED_MAPPINGS, static (HidDefinitionValue value, out int key) => value.TryGetInt32(out key)),
           properties.GetInt32("reportLength"));

HidDeviceDefinitions<MyDeviceData> definitions = HidDeviceDefinitionsLoader.Load("devices.json", ReadData);
```

Every property has to be read by the provider, so a typo is an error instead of a silently ignored value.
Invalid files throw a `HidDefinitionException` that contains the file, line and position of the problem.

## Watching Devices
The watcher reports every connected device matching a definition and reports again whenever devices are plugged in or out.
A device is described once while it stays connected, so describing it can open it without other devices plugged in or out causing it again.
If describing fails, for example while another program holds the device, it's tried again after `DescribeRetryInterval` (2 seconds).
While it keeps failing, every retry waits twice as long as the one before (up to 5 minutes) until devices are plugged in or out.
```csharp
public sealed record MyDeviceDescriptor(DeviceId Id, string DevicePath, HidDeviceDefinition<MyDeviceData> Definition)
    : DeviceDescriptor(Id, Definition.DeviceType, "My Vendor", Definition.Model);

protected override IDeviceWatcher<MyDeviceDescriptor> CreateWatcher()
    => new HidDeviceWatcher<MyDeviceDescriptor, MyDeviceData>(DEFINITIONS,
                                                              (device, definition) => [new MyDeviceDescriptor(new DeviceId("MyProvider", device.GetSerialNumber()), device.DevicePath, definition)],
                                                              new HidDeviceWatcherOptions<MyDeviceData>
                                                              {
                                                                  TimeProvider = Options.TimeProvider,
                                                                  Logger = Logger,
                                                                  // Devices of the vendor that aren't defined are logged once with their ids
                                                                  UndefinedVendorIds = [0x1234]
                                                              });
```

The watcher finds the HID-devices of this machine. To test a provider with devices of your own, implement `IHidDeviceList` and pass it as `DeviceList`.

## Watching Device Changes
Providers whose SDK or service finds the devices itself can let the system tell them when to look again, instead of polling.
The watcher enumerates after the USB, HID or serial devices of the system changed, when a snapshot is requested, for example from a device event of the SDK, and every `DeviceWatchOptions.FallbackPollInterval` in case something was missed.
```csharp
protected override IDeviceWatcher<MyDeviceDescriptor> CreateWatcher()
    => new DeviceChangeWatcher<MyDeviceDescriptor>(EnumerateAsync, Options.Watch.FallbackPollInterval, new DeviceChangeWatcherOptions { TimeProvider = Options.TimeProvider });
```

## Detecting Unknown Devices
Devices of known vendors that aren't defined can be detected as well. Defined devices always use their definition.
A device is first detected by the HID LampArray (Windows Dynamic Lighting) it describes itself with, then by a rule of the provider, for example the range of its product id.
The name of the device is the product name it reports. Every detection is logged.
If the LampArray can't be read, for example while another program holds the device, the product id decides until the LampArray is read on a retry.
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

new HidDeviceWatcher<MyDeviceDescriptor, MyDeviceData>(DEFINITIONS, describe, new HidDeviceWatcherOptions<MyDeviceData> { Logger = Logger, Detection = detection });
```
