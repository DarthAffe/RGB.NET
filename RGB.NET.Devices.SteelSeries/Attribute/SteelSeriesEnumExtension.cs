using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace RGB.NET.Devices.SteelSeries;

internal static class SteelSeriesEnumExtension
{
    #region Properties & Fields

    // The values have no gaps, so they index the names
    private static readonly string[] DEVICE_TYPE_NAMES = GetAPINames<SteelSeriesDeviceType>();
    private static readonly string[] LED_ID_NAMES = GetAPINames<SteelSeriesLedId>();

    #endregion

    #region Methods

    internal static string GetAPIName(this SteelSeriesDeviceType deviceType) => DEVICE_TYPE_NAMES[(int)deviceType];

    internal static string GetAPIName(this SteelSeriesLedId ledId) => LED_ID_NAMES[(int)ledId];

    private static string[] GetAPINames<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] T>()
        where T : struct, Enum
    {
        T[] values = Enum.GetValues<T>();
        string[] names = new string[values.Length];
        foreach (T value in values)
        {
            int index = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            if ((index < 0) || (index >= names.Length)) throw new InvalidOperationException($"The values of {typeof(T).Name} need to start at 0 without gaps.");

            names[index] = typeof(T).GetField(value.ToString())?.GetCustomAttribute<APIName>()?.Name
                        ?? throw new InvalidOperationException($"{typeof(T).Name}.{value} has no API-name.");
        }

        return names;
    }

    #endregion
}
