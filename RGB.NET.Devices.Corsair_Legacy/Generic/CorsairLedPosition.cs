using RGB.NET.Core;

namespace RGB.NET.Devices.CorsairLegacy;

/// <summary>
/// Represents a LED as the CUE-SDK reports it.
/// </summary>
/// <param name="Id">The id of the LED.</param>
/// <param name="Bounds">The rectangle of the LED in mm.</param>
internal readonly record struct CorsairLedPosition(CorsairLedId Id, Rectangle Bounds);
