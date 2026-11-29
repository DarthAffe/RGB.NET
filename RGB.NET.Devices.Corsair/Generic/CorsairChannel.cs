using System.Collections.Immutable;

namespace RGB.NET.Devices.Corsair;

/// <summary>
/// Represents a channel of an iCUE device, like a fan port of a controller.
/// </summary>
/// <param name="LedCount">The number of LEDs of the channel.</param>
/// <param name="Devices">The devices connected to the channel.</param>
internal sealed record CorsairChannel(int LedCount, ImmutableArray<CorsairChannelDevice> Devices);
