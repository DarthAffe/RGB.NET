using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using RGB.NET.Core;
using RGB.NET.Devices.Asus;
using RGB.NET.Devices.CoolerMaster;
using RGB.NET.Devices.Corsair;
using RGB.NET.Devices.DynamicLighting;
using RGB.NET.Devices.Logitech;
using RGB.NET.Devices.Msi;
using RGB.NET.Devices.Novation;
using RGB.NET.Devices.OpenRGB;
using RGB.NET.Devices.PicoPi;
using RGB.NET.Devices.PlayStation;
using RGB.NET.Devices.Razer;
using RGB.NET.Devices.SteelSeries;
using RGB.NET.Devices.Wooting;

namespace RGB.NET.Samples;

/// <summary>
/// Contains the providers the samples can load. Only providers that work without configuration are listed.
/// </summary>
internal static class KnownProviders
{
    #region Methods

    /// <summary>
    /// Creates the factories of all providers supported on this platform.
    /// </summary>
    /// <returns>The factories by the case-insensitive name of the provider.</returns>
    public static Dictionary<string, Func<IRGBDeviceProvider>> Create()
    {
        Dictionary<string, Func<IRGBDeviceProvider>> providers = new(StringComparer.OrdinalIgnoreCase)
        {
            ["openrgb"] = () => new OpenRGBDeviceProvider(),
            ["picopi"] = () => new PicoPiDeviceProvider(),
            ["playstation"] = () => new PlayStationDeviceProvider(),
            ["wooting"] = () => new WootingDeviceProvider(),
        };

        if (OperatingSystem.IsWindows())
            AddWindowsProviders(providers);

        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
            AddWindowsAndMacProviders(providers);

        return providers;
    }

    [SupportedOSPlatform("windows")]
    private static void AddWindowsProviders(Dictionary<string, Func<IRGBDeviceProvider>> providers)
    {
        providers["asus"] = () => new AsusDeviceProvider();
        providers["coolermaster"] = () => new CoolerMasterDeviceProvider();
        providers["corsair"] = () => new CorsairDeviceProvider();
        providers["dynamiclighting"] = () => new DynamicLightingDeviceProvider();
        providers["logitech"] = () => new LogitechDeviceProvider();
        providers["msi"] = () => new MsiDeviceProvider();
        providers["novation"] = () => new NovationDeviceProvider();
        providers["razer"] = () => new RazerDeviceProvider();
    }

    [SupportedOSPlatform("windows")]
    [SupportedOSPlatform("macos")]
    private static void AddWindowsAndMacProviders(Dictionary<string, Func<IRGBDeviceProvider>> providers)
        => providers["steelseries"] = () => new SteelSeriesDeviceProvider();

    #endregion
}
