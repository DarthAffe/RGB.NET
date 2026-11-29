using System;
using System.Collections.Generic;

namespace RGB.NET.Core.Tests.Color;

/// <summary>
/// Textbook color space conversions in double precision to check the float implementations against.
/// </summary>
internal static class ColorReference
{
    #region Methods

    /// <summary>
    /// Gets colors spread over the whole RGB cube, including grays and colors with two equal components.
    /// </summary>
    public static IEnumerable<Core.Color> Colors()
    {
        const int STEPS = 24;
        for (int r = 0; r <= STEPS; r++)
            for (int g = 0; g <= STEPS; g++)
                for (int b = 0; b <= STEPS; b++)
                    yield return new Core.Color(1, r / (float)STEPS, g / (float)STEPS, b / (float)STEPS);

        Random random = new(42);
        for (int i = 0; i < 10_000; i++)
            yield return new Core.Color(1, random.NextSingle(), random.NextSingle(), random.NextSingle());
    }

    public static (double h, double s, double v) Hsv(Core.Color color)
    {
        double r = color.R, g = color.G, b = color.B;
        double max = Math.Max(Math.Max(r, g), b);
        double min = Math.Min(Math.Min(r, g), b);
        double delta = max - min;
        if (delta <= 0) return (0, 0, max);

        double hue;
        if (max == r) hue = (g - b) / delta;
        else if (max == g) hue = 2 + ((b - r) / delta);
        else hue = 4 + ((r - g) / delta);

        hue = ((hue * 60) + 360) % 360;
        return (hue, delta / max, max);
    }

    public static (double x, double y, double z) Xyz(Core.Color color)
    {
        double r = Linear(color.R) * 100, g = Linear(color.G) * 100, b = Linear(color.B) * 100;
        return ((r * 0.4123907993) + (g * 0.3575843394) + (b * 0.1804807884),
                (r * 0.2126390059) + (g * 0.7151686788) + (b * 0.07219231536),
                (r * 0.01933081872) + (g * 0.1191947798) + (b * 0.9505321522));
    }

    public static (double l, double a, double b) Lab(Core.Color color)
    {
        (double x, double y, double z) = Xyz(color);
        double fx = LabF(x / 95.04559271), fy = LabF(y / 100.0), fz = LabF(z / 108.9057751);
        return ((116 * fy) - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    public static (double h, double c, double l) Hcl(Core.Color color)
    {
        (double l, double a, double b) = Lab(color);
        double h = Math.Atan2(b, a) * (180 / Math.PI);
        return (h < 0 ? h + 360 : h, Math.Sqrt((a * a) + (b * b)), l);
    }

    /// <summary>
    /// Gets the difference of two hues on the circle.
    /// </summary>
    public static double HueDifference(double hue1, double hue2)
    {
        double difference = Math.Abs(hue1 - hue2) % 360;
        return Math.Min(difference, 360 - difference);
    }

    private static double Linear(double c) => c > 0.04045 ? Math.Pow((c + 0.055) / 1.055, 2.4) : c / 12.92;

    private static double LabF(double t)
    {
        const double EPSILON = 216.0 / 24389.0;
        const double KAPPA = 24389.0 / 27.0;
        return t > EPSILON ? Math.Cbrt(t) : ((KAPPA * t) + 16) / 116;
    }

    #endregion
}
