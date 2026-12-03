using RGB.NET.Core;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// Creates the surfaces of the provider tests.
/// </summary>
internal static class TestSurface
{
    // the tests set the colors once and expect them to be sent again by later frames, after a reconnect for example
    public static RGBSurface Create() => new(new SurfaceOptions { ClearBeforeRender = false });
}
