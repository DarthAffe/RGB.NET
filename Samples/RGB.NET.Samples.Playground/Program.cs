using System;
using Avalonia;

namespace RGB.NET.Samples.Playground;

/// <summary>
/// A playground to try RGB.NET: providers are added and removed, devices are simulated, moved and corrected, and every frame sent to the devices is shown live.
/// </summary>
internal static class Program
{
    #region Methods

    [STAThread]
    public static int Main(string[] args)
        => AppBuilder.Configure<App>()
                     .UsePlatformDetect()
                     .StartWithClassicDesktopLifetime(args);

    #endregion
}
