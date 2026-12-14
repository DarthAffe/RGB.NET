namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Represents an entertainment configuration of a bridge, an entertainment area in the Hue app.
/// </summary>
/// <param name="Id">The id of the configuration.</param>
/// <param name="Name">The name of the configuration set in the Hue app.</param>
/// <param name="ChannelCount">The number of channels, every light and every segment of a gradient light is one.</param>
public sealed record PhilipsHueEntertainmentConfiguration(string Id, string Name, int ChannelCount);
