namespace RGB.NET.Devices.Corsair;

/// <summary>
/// Represents a LED as the iCUE-SDK reports it.
/// </summary>
/// <param name="Id">The id of the LED.</param>
/// <param name="X">The horizontal position of the LED.</param>
/// <param name="Y">The vertical position of the LED.</param>
internal readonly record struct CorsairLedPosition(CorsairLedId Id, float X, float Y);
