using System;

namespace RGB.NET.Devices.Novation;

/// <summary>
/// Represents an opened MIDI output port.
/// </summary>
internal interface IMidiOutput : IDisposable
{
    /// <summary>
    /// Sends the specified short message.
    /// </summary>
    /// <param name="message">The message, packed like winmm expects it.</param>
    /// <returns>The MMRESULT of the call, 0 if it was sent.</returns>
    uint Send(uint message);
}
