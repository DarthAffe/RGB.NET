using System;
using System.Collections.Immutable;
using System.Globalization;

namespace RGB.NET.Devices.Msi;

/// <summary>
/// Represents a device as the Mystic Light SDK reports it.
/// </summary>
/// <param name="Type">The type of the device, like "MSI_MB". The SDK addresses the device by it.</param>
/// <param name="LedCount">The number of LEDs of the device.</param>
internal sealed record MsiSdkDevice(string Type, int LedCount)
{
    #region Methods

    /// <summary>
    /// Creates the devices from the arrays the SDK reports.
    /// </summary>
    /// <param name="types">The types of the devices.</param>
    /// <param name="ledCounts">The number of LEDs of the devices. The SDK reports them as strings.</param>
    /// <returns>The devices. A LED count that is not a number is 0.</returns>
    internal static ImmutableArray<MsiSdkDevice> From(ImmutableArray<string> types, ImmutableArray<string> ledCounts)
    {
        int count = Math.Min(types.Length, ledCounts.Length);

        ImmutableArray<MsiSdkDevice>.Builder devices = ImmutableArray.CreateBuilder<MsiSdkDevice>(count);
        for (int i = 0; i < count; i++)
            devices.Add(new MsiSdkDevice(types[i], int.TryParse(ledCounts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ledCount) ? ledCount : 0));

        return devices.MoveToImmutable();
    }

    #endregion
}
