using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using Microsoft.Extensions.Configuration;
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
using RGB.NET.Hosting;

namespace RGB.NET.Samples;

/// <summary>
/// Adds the providers of the hosting samples from the configuration.
/// <c>RgbNet:Providers</c> lists their names, without it all providers of this platform are added. <c>RgbNet:&lt;Name&gt;</c> holds the options of a provider.
/// </summary>
internal static class HostedProviders
{
    #region Methods

    /// <summary>
    /// Adds the providers listed in the configuration.
    /// </summary>
    /// <param name="rgb">The builder to add the providers to.</param>
    /// <param name="configuration">The section <c>RgbNet</c> of the configuration.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">A listed provider is unknown or not available on this platform.</exception>
    public static RgbNetBuilder AddProviders(this RgbNetBuilder rgb, IConfiguration configuration)
    {
        Dictionary<string, Action<RgbNetBuilder, IConfiguration>> available = Create();

        string[] names = [.. configuration.GetSection("Providers").GetChildren().Select(x => x.Value).OfType<string>()];
        if (names.Length == 0)
            names = [.. available.Keys.Order(StringComparer.Ordinal)];

        foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!available.TryGetValue(name, out Action<RgbNetBuilder, IConfiguration>? add))
                throw new InvalidOperationException($"Unknown provider or not available on this platform: {name}. Available providers: {string.Join(", ", available.Keys.Order(StringComparer.Ordinal))}");

            add(rgb, configuration.GetSection(name));
        }

        return rgb;
    }

    private static Dictionary<string, Action<RgbNetBuilder, IConfiguration>> Create()
    {
        Dictionary<string, Action<RgbNetBuilder, IConfiguration>> providers = new(StringComparer.OrdinalIgnoreCase)
        {
            ["openrgb"] = (rgb, options) => rgb.AddProvider<OpenRGBDeviceProvider, OpenRGBDeviceProviderOptions>(options),
            ["picopi"] = (rgb, options) => rgb.AddProvider<PicoPiDeviceProvider, PicoPiDeviceProviderOptions>(options),
            ["playstation"] = (rgb, options) => rgb.AddProvider<PlayStationDeviceProvider, PlayStationDeviceProviderOptions>(options),
            ["wooting"] = (rgb, options) => rgb.AddProvider<WootingDeviceProvider, WootingDeviceProviderOptions>(options),
        };

        if (OperatingSystem.IsWindows())
            AddWindowsProviders(providers);

        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
            AddWindowsAndMacProviders(providers);

        return providers;
    }

    [SupportedOSPlatform("windows")]
    private static void AddWindowsProviders(Dictionary<string, Action<RgbNetBuilder, IConfiguration>> providers)
    {
        providers["asus"] = (rgb, options) => rgb.AddProvider<AsusDeviceProvider, AsusDeviceProviderOptions>(options);
        providers["coolermaster"] = (rgb, options) => rgb.AddProvider<CoolerMasterDeviceProvider, CoolerMasterDeviceProviderOptions>(options);
        providers["corsair"] = (rgb, options) => rgb.AddProvider<CorsairDeviceProvider, CorsairDeviceProviderOptions>(options);
        providers["dynamiclighting"] = (rgb, options) => rgb.AddProvider<DynamicLightingDeviceProvider, DynamicLightingDeviceProviderOptions>(options);
        providers["logitech"] = (rgb, options) => rgb.AddProvider<LogitechDeviceProvider, LogitechDeviceProviderOptions>(options);
        providers["msi"] = (rgb, options) => rgb.AddProvider<MsiDeviceProvider, MsiDeviceProviderOptions>(options);
        providers["novation"] = (rgb, options) => rgb.AddProvider<NovationDeviceProvider, NovationDeviceProviderOptions>(options);
        providers["razer"] = (rgb, options) => rgb.AddProvider<RazerDeviceProvider, RazerDeviceProviderOptions>(options);
    }

    [SupportedOSPlatform("windows")]
    [SupportedOSPlatform("macos")]
    private static void AddWindowsAndMacProviders(Dictionary<string, Action<RgbNetBuilder, IConfiguration>> providers)
        => providers["steelseries"] = (rgb, options) => rgb.AddProvider<SteelSeriesDeviceProvider, SteelSeriesDeviceProviderOptions>(options);

    #endregion
}
