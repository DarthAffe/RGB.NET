[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Novation-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new NovationDeviceProvider());
```

Supported are the Launchpad S, Mini, MK2, Pro (also with the [performance firmware](https://github.com/mat1jaczyyy/lpp-performance-cfw)) and Mini MK3. They are found by the names of their MIDI ports, which are checked every `DeviceWatchOptions.PollInterval`, so launchpads plugged in later are found.

The Launchpad Pro and Mini MK3 are switched to their programmer mode while they are used. When the provider stops or releases the control the Pro returns to its note layout and the Mini MK3 to its live mode.  
Their support is written after the programmer's reference manuals of Novation and not tested on the hardware. Feedback is welcome.

A MIDI port can only be used by one application. If another application, like a DAW, needs the launchpad, release the control with `ReleaseControlAsync`. The LEDs are turned off and the ports are closed until `ResumeControlAsync`.

# Required SDK
This provider does not require an additional SDK. It uses the MIDI functions of Windows (winmm).
