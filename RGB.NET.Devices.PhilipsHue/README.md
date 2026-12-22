[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for [Philips Hue](https://www.philips-hue.com/)-lights through the entertainment areas of a Hue bridge.

## Usage
This provider does not load anything by default and requires the bridges to be configured in the options.

Every bridge needs the keys of a registered application. To get them, press the link button of the bridge, then register within 30 seconds.

```csharp
PhilipsHueCredentials credentials = await PhilipsHueBridge.RegisterAsync("192.168.0.42", "MyApp", "Desktop");
```

The keys stay valid until the application is removed in the Hue app or the bridge is reset, so store them with the address.  
The colors go to an entertainment area, which is created in the Hue app. If the bridge has more than one, set its name or id in the definition, otherwise the first by name is used and a warning is logged. `PhilipsHueBridge.GetEntertainmentConfigurationsAsync` lists them.

```csharp
PhilipsHueDeviceProviderOptions options = new()
{
    BridgeDefinitions = [new PhilipsHueBridgeDefinition("192.168.0.42", credentials.ApplicationKey, credentials.ClientKey, "TV area")]
};

await surface.AddProviderAsync(new PhilipsHueDeviceProvider(options));
```

You can also override the manufacturer and device model in the definition.

Every definition is one device, a bridge streams to one entertainment area at a time. A bridge configured twice, for example by name and by IP, is only loaded once.  
The bridges are checked every `DeviceWatchOptions.PollInterval`, bridges that are offline are disconnected and connected again once they answer.

Every channel of the entertainment area is a LED, `LedId.Custom1` is the channel with the id 0. A light is one channel, gradient lights have one per segment.  
The LEDs are placed like the lights in the entertainment area in the Hue app, seen from above with the screen at the top. A device whose lights are added, removed or moved is replaced by a new device.

# Required SDK
This provider does not require an additional SDK. It uses [BouncyCastle](https://www.bouncycastle.org/) for the DTLS of the stream.

The bridges are asked through the CLIP API version 2 over HTTPS. Their certificates are checked against the roots of Philips Hue and Signify, the name in the certificate is not checked as bridges are addressed by IP.  
The colors are streamed through the Entertainment API, a DTLS session to UDP port 2100 of the bridge. They are sent at most every 20 ms, and every second without changes so the bridge does not end the streaming.

While another application streams to the entertainment area, for example the Hue Sync app, the provider waits until it stops.  
It checks that with every poll, or with the delays of `DeviceWatchOptions.ReconnectRetry` if the devices are not watched. The same applies if the streaming cannot be started.  
When the provider releases the control or stops, the streaming is stopped and the lights show what they showed before. If the bridge ends the streaming, it is started again with the next poll.

# Automatic device discovery
Due to the requirement of an additional dependency and the requirement to register with every bridge anyway automatic discovery is not part of the provider.

Hue bridges announce themselves as `_hue._tcp` service. The [discovery endpoint](https://discovery.meethue.com/) of Philips Hue lists the bridges in your network, too.
