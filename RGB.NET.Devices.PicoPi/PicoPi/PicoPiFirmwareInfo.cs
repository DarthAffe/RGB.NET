using System.Collections.Generic;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents what the firmware of a Pico reports about itself.
/// </summary>
/// <param name="Id">The unique id of the board.</param>
/// <param name="Version">The version of the firmware.</param>
/// <param name="Channels">The channels with their led counts and pins.</param>
internal sealed record PicoPiFirmwareInfo(string Id, int Version, IReadOnlyList<(int channel, int ledCount, int pin)> Channels);
