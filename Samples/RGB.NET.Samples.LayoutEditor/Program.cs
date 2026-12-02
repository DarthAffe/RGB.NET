using System;
using Avalonia;

namespace RGB.NET.Samples.LayoutEditor;

/// <summary>
/// A minimal editor for layout files: the device and its LEDs are edited and saved with RGB.NET.Layout.
/// A layout file can be passed as the first argument.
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
