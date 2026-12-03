using System.Text.RegularExpressions;
using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <summary>
/// Represents a record containing regex that matches to an ASUS device model and a LED mapping mapping to Light indexes.
/// </summary>
/// <param name="Regex">The regex matching the model of the keyboard.</param>
/// <param name="LedMapping">The mapping of the extra LEDs to the indices of the lights of the keyboard.</param>
public sealed record AsusKeyboardExtraMapping(Regex Regex, LedMapping<int> LedMapping);
