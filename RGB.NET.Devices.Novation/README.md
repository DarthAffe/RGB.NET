[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Novation-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new NovationDeviceProvider());
```

Supported are the Launchpad S, Mini, MK2, Pro (also with the open source firmware) and Mini MK3. They are found by the names of their MIDI ports, which are checked every `DeviceWatchOptions.PollInterval`, so launchpads plugged in later are found.

A MIDI port can only be used by one application. If another application, like a DAW, needs the launchpad, release the control with `ReleaseControlAsync`. The LEDs are turned off and the ports are closed until `ResumeControlAsync`.

# Required SDK
This provider does not require an additional SDK. It uses the MIDI functions of Windows (winmm).
