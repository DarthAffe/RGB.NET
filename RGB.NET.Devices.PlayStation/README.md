[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Sony PlayStation controllers.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new PlayStationDeviceProvider());
```

Supported are the DualShock 4 (also through the wireless adapter), the DualSense and the DualSense Edge, connected by USB or bluetooth. Controllers connected later are found.

| LED | DualShock 4 | DualSense / DualSense Edge |
|---|---|---|
| `GameController1` | Lightbar | Lightbar |
| `GameController2` to `GameController6` | | Player LEDs from left to right |

The player LEDs only turn on or off, any color that is not black turns them on. The mic-mute LED stays with the controller and keeps showing whether the microphone is muted.

The controllers are written at most 30 times per second, `MinUpdateInterval` in the options changes that. When the provider stops they are turned off, unless the control is released.

A controller is identified by its device path. Connected by bluetooth instead of USB, or to another USB port, it is another device.

## Other applications
Only the lighting is written, rumble and the triggers stay with games and Steam. They can write the lighting as well, the last report wins.
To leave the lighting to them for a while, release the control with `ReleaseControlAsync`. Until `ResumeControlAsync` the controllers are closed and keep the last colors.

- DS4Windows and reWASD in exclusive mode open the controller exclusively. The controller is logged and tried again with growing delays of up to five minutes, or right away when a HID-device is connected or removed.
- HidHide hides the controller from applications that are not on its allow-list.
- Over bluetooth, writing the lighting switches the controller to its full input reports until it is turned off. This can break the inputs of games and other applications using DirectInput until then. Set `IsBluetoothEnabled` in the options to `false` to only load controllers connected by USB.
- On Linux the hid-playstation driver sets the lighting and the player LEDs as well.

# Required SDK
This provider does not require an additional SDK. The controllers are written through HID with the reports of the [hid-playstation](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c) driver of Linux.

On Windows the reports are written through a synchronous handle, since the overlapped writes of HidSharp fail after the first report. Bluetooth is only tested on Windows.
