using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Color;

internal static class ColorAssert
{
    public static void AreClose(Core.Color expected, Core.Color actual, float tolerance = 1E-6f)
        => Assert.IsTrue(expected.IsCloseTo(actual, tolerance),
                         $"Expected [A: {expected.A}, R: {expected.R}, G: {expected.G}, B: {expected.B}] but was [A: {actual.A}, R: {actual.R}, G: {actual.G}, B: {actual.B}]");
}
