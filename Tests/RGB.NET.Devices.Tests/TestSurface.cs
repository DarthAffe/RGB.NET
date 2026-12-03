using RGB.NET.Core;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// Creates the surfaces of the provider tests.
/// </summary>
internal static class TestSurface
{
    // The tests set the colors once and expect later frames to send them again
    public static RGBSurface Create() => new(new SurfaceOptions { ClearBeforeRender = false });
}
