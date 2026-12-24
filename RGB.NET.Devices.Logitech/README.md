[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Logitech-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new LogitechDeviceProvider());
```

Since the Logitech SDK does not provide device information, devices are found by their HID-definitions.  
Wireless devices are found through their Lightspeed receiver, which is asked for the devices connected to it.  
The G915 and G915 X TKL are also found by their receiver alone, unless it only reports other known devices, like a mouse using the same kind of receiver.  
The receiver is asked when it's plugged in and on every rescan, so a wireless device that's switched on later is found after `RequestRescan()`, after the receiver is plugged in again or after the provider is restarted.  
You can add detection for additional devices by adding definitions for them.  
The definitions are JSON files, the known devices are embedded into the provider. Additional ones are loaded from a file of your own:

```json
{
  "format": 1,
  "vendorId": "0x046D",
  "devices": [
    { "productId": "0x1234", "type": "Keyboard", "model": "New Keyboard", "kind": "PerKey" },
    { "productId": "0x1235", "type": "Mouse", "model": "New Mouse", "kind": "Zones", "zoneType": "Mouse", "zones": 2 },
    { "productId": "0x1236", "type": "Headset", "model": "New Headset", "kind": "PerDevice" },
    { "productId": "0x1237", "type": "Keypad", "model": "New Keypad", "kind": "PerKey", "ledMapping": { "Keypad1": "G_1", "Keypad2": "G_2" } }
  ]
}
```

```csharp
LogitechDeviceProviderOptions options = new() { DeviceDefinitions = LogitechDeviceDefinitions.Default.With(LogitechDeviceDefinitions.Load("my-devices.json")) };

await surface.AddProviderAsync(new LogitechDeviceProvider(options));
```

`kind` is how the SDK drives the device: `PerKey`, `Zones` or `PerDevice`. Zone devices name the `LogitechDeviceType` of their zones and the number of zones, `zoneOffset` optionally skips the first ones.  
PerKey devices use the keys of a full keyboard, `ledMapping` maps the LED ids to other `LogitechLedId`s.  
Invalid files throw a `HidDefinitionException` with the line and position of the problem. Definitions can also be added in code:

```csharp
LogitechDeviceDefinitions.Default.With([new(LogitechDeviceDefinitions.VENDOR_ID, 0x1234, RGBDeviceType.Mouse, "New Mouse", new LogitechZoneData(LedMappings.ZoneMouse, LogitechDeviceType.Mouse, 2))]);
```

Wireless devices go into `LogitechDeviceProviderOptions.WirelessDeviceDefinitions` with the product id their receiver reports, new receivers into `LogitechDeviceProviderOptions.ReceiverProductIds`.

The SDK can't control multiple devices of the same kind separately, so only the first per-key device, the first single-color device and the first zone device of each type is loaded.

# Required SDK
This providers requires native SDK-dlls and G HUB or LGS to be running.  
You can get them directly from Logitech at [https://www.logitechg.com/en-us/innovation/developer-lab.html](https://www.logitechg.com/en-us/innovation/developer-lab.html) (Direct Link: [https://www.logitechg.com/sdk/LED_SDK_9.00.zip](https://www.logitechg.com/sdk/LED_SDK_9.00.zip))

Since the SDK-dlls are native it's important to use the correct architecture you're building your application for. (If in doubt you can always include both.)

### x64
`Lib\LogitechLedEnginesWrapper\x64\LogitechLedEnginesWrapper.dll` from the SDK-zip needs to be distributed as `<application-directory>\x64\LogitechLedEnginesWrapper.dll`

### x86
`Lib\LogitechLedEnginesWrapper\x86\LogitechLedEnginesWrapper.dll` from the SDK-zip needs to be distributed as `<application-directory>\x86\LogitechLedEnginesWrapper.dll`

You can use other, custom paths by adding them to `LogitechDeviceProviderOptions.LibrarySearchPaths`.
