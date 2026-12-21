[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Debug-Devices.

> This provider is only for debug and test purposes!

## Usage
This provider simulates devices built from layouts. It doesn't load anything by default.

```csharp
await using DebugDeviceProvider provider = new();
DeviceId keyboard = provider.SimulateArrive(DeviceLayoutSerializer.Load("<Path to layout-file>"), "keyboard");

await surface.AddProviderAsync(provider);
```

Simulated devices go through the watcher like real hardware, so hot-plugging, write failures and lost sessions can be tested without hardware:

```csharp
provider.SimulateDepart(keyboard);              // the device is disconnected
provider.SimulateArrive(layout, "keyboard");    // and comes back

provider.FailNextWrites(keyboard, 3);           // the next three writes fail
provider.SimulateSessionLost();                 // all devices are disconnected until
provider.SimulateSessionRestored();             // the session is available again

ImmutableArray<RecordedWrite> writes = provider.GetWrites(keyboard);
provider.ClearWrites();
```

A keyboard can have a physical and a logical layout, it is built from the variant of the physical layout and reports both in its `IKeyboardDeviceInfo`:

```csharp
provider.SimulateArrive(layout, "keyboard", KeyboardLayoutType.ISO, "DE");
```

`GetWrites` needs `DebugDeviceProviderOptions.RecordWrites`, it is off by default since every recorded write allocates.
To add more than one provider to a surface, give each its own `DebugDeviceProviderOptions.Name`.

# Required SDK
This provider does not require an additional SDK.
