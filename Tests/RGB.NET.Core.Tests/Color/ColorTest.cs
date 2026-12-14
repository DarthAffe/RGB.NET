using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Intrinsics;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Color;

[TestClass]
public class ColorTest
{
    #region Basics

    [TestMethod]
    public void VerifyTransparent()
    {
        Core.Color transparent = Core.Color.Transparent;

        Assert.AreEqual(0, transparent.A, "A is not 0");
        Assert.AreEqual(0, transparent.R, "R is not 0");
        Assert.AreEqual(0, transparent.G, "G is not 0");
        Assert.AreEqual(0, transparent.B, "B is not 0");
    }

    #region HashCode

    [TestMethod]
    public void GetHashCodeTestEqual()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(100, 68, 32, 255);

        Assert.AreEqual(color1.GetHashCode(), color2.GetHashCode());
    }

    [TestMethod]
    public void GetHashCodeTestNotEqualA()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(99, 68, 32, 255);

        Assert.AreNotEqual(color1.GetHashCode(), color2.GetHashCode());
    }

    [TestMethod]
    public void GetHashCodeTestNotEqualR()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(100, 69, 32, 255);

        Assert.AreNotEqual(color1.GetHashCode(), color2.GetHashCode());
    }

    [TestMethod]
    public void GetHashCodeTestNotEqualG()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(100, 68, 200, 255);

        Assert.AreNotEqual(color1.GetHashCode(), color2.GetHashCode());
    }

    [TestMethod]
    public void GetHashCodeTestNotEqualB()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(100, 68, 32, 0);

        Assert.AreNotEqual(color1.GetHashCode(), color2.GetHashCode());
    }

    [TestMethod]
    public void GetHashCodeTestNegativeZero()
    {
        Core.Color color1 = new(0, 0.5f, 0, 0);
        Core.Color color2 = new(-0f, 0.5f, -0f, -0f);

        Assert.AreEqual(color1, color2);
        Assert.AreEqual(color1.GetHashCode(), color2.GetHashCode());
    }

    #endregion

    #region Equality

    [TestMethod]
    public void EqualityTestEqual()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(100, 68, 32, 255);

        Assert.IsTrue(color1.Equals(color2), $"Equals returns false on equal colors {color1} and {color2}");
        Assert.IsTrue(color1 == color2, $"Equal-operator returns false on equal colors {color1} and {color2}");
        Assert.IsFalse(color1 != color2, $"Not-Equal-operator returns true on equal colors {color1} and {color2}");
    }

    [TestMethod]
    public void EqualityTestNotEqualA()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(99, 68, 32, 255);

        Assert.IsFalse(color1.Equals(color2), $"Equals returns true on not equal colors {color1} and {color2}");
        Assert.IsFalse(color1 == color2, $"Equal-operator returns true on not equal colors {color1} and {color2}");
        Assert.IsTrue(color1 != color2, $"Not-Equal-operator returns false on not equal colors {color1} and {color2}");
    }

    [TestMethod]
    public void EqualityTestNotEqualR()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(100, 69, 32, 255);

        Assert.IsFalse(color1.Equals(color2), $"Equals returns true on not equal colors {color1} and {color2}");
        Assert.IsFalse(color1 == color2, $"Equal-operator returns true on not equal colors {color1} and {color2}");
        Assert.IsTrue(color1 != color2, $"Not-Equal-operator returns false on not equal colors {color1} and {color2}");
    }

    [TestMethod]
    public void EqualityTestNotEqualG()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(100, 68, 200, 255);

        Assert.IsFalse(color1.Equals(color2), $"Equals returns true on not equal colors {color1} and {color2}");
        Assert.IsFalse(color1 == color2, $"Equal-operator returns true on not equal colors {color1} and {color2}");
        Assert.IsTrue(color1 != color2, $"Not-Equal-operator returns false on not equal colors {color1} and {color2}");
    }

    [TestMethod]
    public void EqualityTestNotEqualB()
    {
        Core.Color color1 = Core.Color.FromArgb(100, 68, 32, 255);
        Core.Color color2 = Core.Color.FromArgb(100, 68, 32, 0);

        Assert.IsFalse(color1.Equals(color2), $"Equals returns true on not equal colors {color1} and {color2}");
        Assert.IsFalse(color1 == color2, $"Equal-operator returns true on not equal colors {color1} and {color2}");
        Assert.IsTrue(color1 != color2, $"Not-Equal-operator returns false on not equal colors {color1} and {color2}");
    }

    [TestMethod]
    public void EqualityIsExact()
    {
        Core.Color color1 = new(1, 0.5f, 0.5f, 0.5f);
        Core.Color color2 = new(1, 0.5f + 1E-7f, 0.5f, 0.5f);

        Assert.AreNotEqual(color1, color2);
        Assert.IsTrue(color1.IsCloseTo(color2));
    }

    [TestMethod]
    public void WorksAsDictionaryKey()
    {
        HashSet<Core.Color> colors = [Core.Color.FromRgb(1, 2, 3), Core.Color.FromRgb(1, 2, 3), Core.Color.FromRgb(3, 2, 1)];

        Assert.HasCount(2, colors);
    }

    [TestMethod]
    public void IsCloseToDefaultIsHalfAByteStep()
    {
        Core.Color color = Core.Color.FromRgb(100, 100, 100);

        Assert.IsTrue(color.IsCloseTo(new Core.Color(1, (100 / 255.0f) + (0.9f / 512.0f), 100 / 255.0f, 100 / 255.0f)));
        Assert.IsFalse(color.IsCloseTo(Core.Color.FromRgb(101, 100, 100)));
    }

    [TestMethod]
    public void IsCloseToRespectsTolerance()
    {
        Core.Color color = new(1, 0.5f, 0.5f, 0.5f);

        Assert.IsTrue(color.IsCloseTo(new Core.Color(0.9f, 0.4f, 0.6f, 0.5f), 0.11f));
        Assert.IsFalse(color.IsCloseTo(new Core.Color(1, 0.5f, 0.5f, 0.7f), 0.11f));
        Assert.IsTrue(color.IsCloseTo(color, 0));
    }

    #endregion

    #endregion

    #region Construction

    [TestMethod]
    public void ConstructorTest()
    {
        Core.Color color = new(0.3315f, 0.25341f, 0.55367f, 1);

        Assert.AreEqual(0.3315f, color.A, "A is not 0.3315");
        Assert.AreEqual(0.25341f, color.R, "R is not 0.25341");
        Assert.AreEqual(0.55367f, color.G, "G is not 0.55367");
        Assert.AreEqual(1, color.B, "B is not 1");
    }

    [TestMethod]
    public void ConstructorClampTest()
    {
        Core.Color color1 = new(1.1f, 1.1f, 1.1f, 1.1f);

        Assert.AreEqual(1, color1.A, "A is not 1");
        Assert.AreEqual(1, color1.R, "R is not 1");
        Assert.AreEqual(1, color1.G, "G is not 1");
        Assert.AreEqual(1, color1.B, "B is not 1");

        Core.Color color2 = new(-1.0f, -1.0f, -1.0f, -1.0f);

        Assert.AreEqual(0, color2.A, "A is not 0");
        Assert.AreEqual(0, color2.R, "R is not 0");
        Assert.AreEqual(0, color2.G, "G is not 0");
        Assert.AreEqual(0, color2.B, "B is not 0");
    }

    [TestMethod]
    public void ConstructorNaNIsZero()
    {
        Assert.AreEqual(new Core.Color(0f, 0, 0, 0), new Core.Color(float.NaN, float.NaN, float.NaN, float.NaN));
        Assert.AreEqual(new Core.Color(1f, 0, 0.5f, 0), new Core.Color(1f, float.NaN, 0.5f, float.NaN));
        Assert.AreEqual(new Core.Color(1f, 1, 0, 0), Core.Color.FromVector128(Vector128.Create(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NaN)));
    }

    [TestMethod]
    public void FromVector128Test()
    {
        Core.Color color = Core.Color.FromVector128(Vector128.Create(0.25f, 0.5f, 0.75f, 1f));

        Assert.AreEqual(new Core.Color(0.25f, 0.5f, 0.75f, 1f), color);
    }

    [TestMethod]
    public void FromVector128ClampTest()
    {
        Core.Color color = Core.Color.FromVector128(Vector128.Create(-1f, 1.1f, 0.5f, 2f));

        Assert.AreEqual(new Core.Color(0f, 1f, 0.5f, 1f), color);
    }

    [TestMethod]
    public void FromRgbTest()
    {
        Core.Color color = Core.Color.FromRgb(10, 120, 255);

        Assert.AreEqual(255, color.A8, "A is not 255");
        Assert.AreEqual(10, color.R8, "R is not 10");
        Assert.AreEqual(120, color.G8, "G is not 120");
        Assert.AreEqual(255, color.B8, "B is not 255");
    }

    [TestMethod]
    public void FromArgbTest()
    {
        Core.Color color = Core.Color.FromArgb(200, 10, 120, 255);

        Assert.AreEqual(200, color.A8, "A is not 200");
        Assert.AreEqual(10, color.R8, "R is not 10");
        Assert.AreEqual(120, color.G8, "G is not 120");
        Assert.AreEqual(255, color.B8, "B is not 255");
    }

    [TestMethod]
    public void FromScRgbTest()
    {
        Assert.AreEqual(new Core.Color(1, 0.25f, 0.5f, 0.75f), Core.Color.FromScRgb(0.25f, 0.5f, 0.75f));
        Assert.AreEqual(new Core.Color(0.3f, 0.25f, 0.5f, 0.75f), Core.Color.FromScRgb(0.25f, 0.5f, 0.75f, 0.3f));
    }

    [TestMethod]
    public void FromArgbIsTheByteValueDividedBy255()
    {
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            byte value = (byte)i;
            float expected = value.GetPercentageFromByteValue();

            Assert.AreEqual(new Core.Color(expected, expected, expected, expected), Core.Color.FromArgb(value, value, value, value), $"{value}");
            Assert.AreEqual(expected, Core.Color.FromArgb(value, 0, 0, 0).A, $"A {value}");
            Assert.AreEqual(expected, Core.Color.FromArgb(0, value, 0, 0).R, $"R {value}");
            Assert.AreEqual(expected, Core.Color.FromArgb(0, 0, value, 0).G, $"G {value}");
            Assert.AreEqual(expected, Core.Color.FromArgb(0, 0, 0, value).B, $"B {value}");
        }
    }

    [TestMethod]
    public void FromHsvTest()
    {
        ColorAssert.AreClose(new Core.Color(1f, 1, 0, 0), Core.Color.FromHsv(0, 1, 1));
        ColorAssert.AreClose(new Core.Color(1f, 0, 1, 0), Core.Color.FromHsv(120, 1, 1));
        ColorAssert.AreClose(new Core.Color(0.5f, 0, 0, 1), Core.Color.FromHsv(240, 1, 1, 0.5f));
    }

    [TestMethod]
    public void WithAlphaTest()
    {
        Core.Color color = Core.Color.FromRgb(10, 20, 30).WithAlpha(0.25f);

        Assert.AreEqual(new Core.Color(0.25f, 10 / 255.0f, 20 / 255.0f, 30 / 255.0f), color);
        Assert.AreEqual(0, color.WithAlpha(-1).A);
    }

    [TestMethod]
    public void WithComponentNaNIsZero()
    {
        Core.Color color = new(1f, 1, 1, 1);

        Assert.AreEqual(new Core.Color(0f, 1, 1, 1), color.WithAlpha(float.NaN));
        Assert.AreEqual(new Core.Color(1f, 0, 1, 1), color.WithRed(float.NaN));
        Assert.AreEqual(new Core.Color(1f, 1, 0, 1), color.WithGreen(float.NaN));
        Assert.AreEqual(new Core.Color(1f, 1, 1, 0), color.WithBlue(float.NaN));
    }

    [TestMethod]
    public void FromHsvNaNIsZero()
    {
        Assert.AreEqual(new Core.Color(1f, 1, 1, 1), Core.Color.FromHsv(0, float.NaN, 1));
        Assert.AreEqual(new Core.Color(1f, 0, 0, 0), Core.Color.FromHsv(0, 1, float.NaN));
        Assert.AreEqual(new Core.Color(0f, 1, 0, 0), Core.Color.FromHsv(0, 1, 1, float.NaN));
    }

    #endregion

    #region Blending

    [TestMethod]
    public void BlendOpaqueTest()
    {
        Core.Color background = Core.Color.FromRgb(255, 0, 0);
        Core.Color foreground = Core.Color.FromRgb(0, 255, 0);

        Assert.AreEqual(foreground, Core.Color.Blend(background, foreground));
    }

    [TestMethod]
    public void BlendTransparentTest()
    {
        Core.Color background = Core.Color.FromRgb(255, 0, 0);
        Core.Color foreground = Core.Color.FromArgb(0, 0, 255, 0);

        Assert.AreEqual(background, Core.Color.Blend(background, foreground));
    }

    [TestMethod]
    public void BlendNaNAlphaKeepsTheBackground()
    {
        Core.Color background = Core.Color.FromRgb(0, 0, 255);
        Core.Color foreground = Core.Color.FromRgb(255, 0, 0).WithAlpha(float.NaN);

        Assert.AreEqual(background, Core.Color.Blend(background, foreground));
    }

    [TestMethod]
    public void BlendUpTest()
    {
        Core.Color background = Core.Color.FromScRgb(0.0f, 0.0f, 0.0f);
        Core.Color foreground = new(0.5f, 1.0f, 1.0f, 1.0f);

        ColorAssert.AreClose(Core.Color.FromScRgb(0.5f, 0.5f, 0.5f), Core.Color.Blend(background, foreground));
    }

    [TestMethod]
    public void BlendDownTest()
    {
        Core.Color background = Core.Color.FromScRgb(1.0f, 1.0f, 1.0f);
        Core.Color foreground = new(0.5f, 0.0f, 0.0f, 0.0f);

        ColorAssert.AreClose(Core.Color.FromScRgb(0.5f, 0.5f, 0.5f), Core.Color.Blend(background, foreground));
    }

    [TestMethod]
    public void BlendTranslucentTest()
    {
        Core.Color background = new(0.5f, 0.2f, 0.4f, 0.6f);
        Core.Color foreground = new(0.25f, 1.0f, 0.5f, 0.0f);

        // Source-over: a = fa + ba * (1 - fa), c = (fc * fa + bc * ba * (1 - fa)) / a
        const float A = 0.25f + (0.5f * 0.75f);
        Core.Color expected = new(A,
                                  ((1.0f * 0.25f) + (0.2f * 0.5f * 0.75f)) / A,
                                  ((0.5f * 0.25f) + (0.4f * 0.5f * 0.75f)) / A,
                                  ((0.0f * 0.25f) + (0.6f * 0.5f * 0.75f)) / A);

        ColorAssert.AreClose(expected, Core.Color.Blend(background, foreground));
    }

    [TestMethod]
    public void BlendOverTransparentTest()
    {
        Core.Color foreground = new(0.5f, 0.2f, 0.4f, 0.6f);

        ColorAssert.AreClose(foreground, Core.Color.Blend(Core.Color.Transparent, foreground));
    }

    [TestMethod]
    public void LerpTest()
    {
        Core.Color from = new(1, 0, 0.2f, 1);
        Core.Color to = new(0, 1, 0.6f, 0);

        Assert.AreEqual(from, Core.Color.Lerp(from, to, 0));
        Assert.AreEqual(to, Core.Color.Lerp(from, to, 1));

        // Premultiplied: the transparent end adds no color
        ColorAssert.AreClose(new Core.Color(0.5f, 0, 0.2f, 1), Core.Color.Lerp(from, to, 0.5f));
    }

    [TestMethod]
    public void LerpSameAlphaTest()
    {
        Core.Color from = new(0.5f, 0, 0.2f, 1);
        Core.Color to = new(0.5f, 1, 0.6f, 0);

        ColorAssert.AreClose(new Core.Color(0.5f, 0.25f, 0.3f, 0.75f), Core.Color.Lerp(from, to, 0.25f));
    }

    [TestMethod]
    public void LerpToTransparentTest()
    {
        Core.Color red = new(1f, 1, 0, 0);

        ColorAssert.AreClose(new Core.Color(0.5f, 1, 0, 0), Core.Color.Lerp(red, Core.Color.Transparent, 0.5f));
        ColorAssert.AreClose(new Core.Color(0.25f, 1, 0, 0), Core.Color.Lerp(Core.Color.Transparent, red, 0.25f));
        Assert.AreEqual(Core.Color.Transparent, Core.Color.Lerp(Core.Color.Transparent, red.WithAlpha(0), 0.5f));
    }

    [TestMethod]
    public void LerpClampTest()
    {
        Core.Color from = new(1f, 0, 0, 0);
        Core.Color to = new(1f, 1, 1, 1);

        Assert.AreEqual(from, Core.Color.Lerp(from, to, -1));
        Assert.AreEqual(to, Core.Color.Lerp(from, to, 2));
        Assert.AreEqual(from, Core.Color.Lerp(from, to, float.NaN));
    }

    #endregion

    #region Conversion

    [TestMethod]
    public void AsVector128Test() => Assert.AreEqual(Vector128.Create(0.1f, 0.2f, 0.3f, 0.4f), new Core.Color(0.1f, 0.2f, 0.3f, 0.4f).AsVector128());

    [TestMethod]
    public void ByteValuesTest()
    {
        Core.Color color = Core.Color.FromArgb(255, 120, 13, 1);

        Assert.AreEqual(255, color.A8, $"A does not equal the color. ({color.A8} != 255)");
        Assert.AreEqual(120, color.R8, $"R does not equal the color. ({color.R8} != 120)");
        Assert.AreEqual(13, color.G8, $"G does not equal the color. ({color.G8} != 13)");
        Assert.AreEqual(1, color.B8, $"B does not equal the color. ({color.B8} != 1)");
    }

    [TestMethod]
    public void ByteToPercentTest()
    {
        Assert.AreEqual(0, Core.Color.FromArgb(0, 0, 0, 0).A);
        Assert.AreEqual(1, Core.Color.FromArgb(255, 0, 0, 0).A);
        Assert.AreEqual(128 / 255.0f, Core.Color.FromArgb(0, 128, 0, 0).R);
        Assert.AreEqual(30 / 255.0f, Core.Color.FromArgb(0, 0, 30, 0).G);
        Assert.AreEqual(201 / 255.0f, Core.Color.FromArgb(0, 0, 0, 201).B);
    }

    [TestMethod]
    public void ByteRoundTripTest()
    {
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            Core.Color color = Core.Color.FromArgb((byte)i, (byte)i, (byte)i, (byte)i);
            Assert.AreEqual((byte)i, color.A8, $"A does not round-trip {i}");
            Assert.AreEqual((byte)i, color.R8, $"R does not round-trip {i}");
            Assert.AreEqual((byte)i, color.G8, $"G does not round-trip {i}");
            Assert.AreEqual((byte)i, color.B8, $"B does not round-trip {i}");
        }
    }

    [TestMethod]
    public void PercentToByteRoundsToNearestTest()
    {
        Assert.AreEqual(0, new Core.Color(0.4f / 255.0f, 0, 0, 0).A8);
        Assert.AreEqual(1, new Core.Color(0.6f / 255.0f, 0, 0, 0).A8);
        Assert.AreEqual(128, new Core.Color(0.5f, 0, 0, 0).A8);
        Assert.AreEqual(191, new Core.Color(0.75f, 0, 0, 0).A8);
        Assert.AreEqual(254, new Core.Color(254.4f / 255.0f, 0, 0, 0).A8);
        Assert.AreEqual(255, new Core.Color(254.6f / 255.0f, 0, 0, 0).A8);
    }

    [TestMethod]
    public void ByteValuesSurviveFloatNoiseTest()
    {
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            float value = ((byte)i).GetPercentageFromByteValue();
            Assert.AreEqual((byte)i, (value * (1 - 1E-5f)).GetByteValueFromPercentage(), $"{i} flips on downward noise");
            Assert.AreEqual((byte)i, (value * (1 + 1E-5f)).GetByteValueFromPercentage(), $"{i} flips on upward noise");
        }
    }

    #endregion

    #region Formatting

    [TestMethod]
    public void ToStringTest() => Assert.AreEqual("#FF780D01", Core.Color.FromArgb(255, 120, 13, 1).ToString());

    [TestMethod]
    public void ToStringGeneralFormatTest()
    {
        Core.Color color = Core.Color.FromArgb(10, 120, 13, 171);

        Assert.AreEqual("#0A780DAB", color.ToString(null));
        Assert.AreEqual("#0A780DAB", color.ToString(""));
        Assert.AreEqual("#0A780DAB", color.ToString("G"));
        Assert.AreEqual("#0A780DAB", color.ToString("g"));
    }

    [TestMethod]
    public void ToStringPercentageFormatTest()
    {
        Core.Color color = new(1, 0.5f, 0.25f, 0);

        Assert.AreEqual("[A: 1, R: 0.5, G: 0.25, B: 0]", color.ToString("F", CultureInfo.InvariantCulture));
        Assert.AreEqual("[A: 1, R: 0.5, G: 0.25, B: 0]", color.ToString("f", CultureInfo.InvariantCulture));
        Assert.AreEqual("[A: 1, R: 0,5, G: 0,25, B: 0]", color.ToString("F", CultureInfo.GetCultureInfo("de-DE")));
    }

    [TestMethod]
    public void ToStringHexIgnoresProviderTest()
        => Assert.AreEqual("#FF780D01", Core.Color.FromArgb(255, 120, 13, 1).ToString(null, CultureInfo.GetCultureInfo("ar-SA")));

    [TestMethod]
    public void ToStringUnsupportedFormatTest()
    {
        Core.Color color = Core.Color.FromRgb(1, 2, 3);

        Assert.ThrowsExactly<FormatException>(() => color.ToString("X"));
        Assert.ThrowsExactly<FormatException>(() => color.ToString("FF"));
    }

    [TestMethod]
    public void InterpolationTest()
    {
        Core.Color color = new(1, 0.5f, 0.25f, 0);

        Assert.AreEqual("#FF804000", $"{color}");
        Assert.AreEqual("[A: 1, R: 0.5, G: 0.25, B: 0]", string.Create(CultureInfo.InvariantCulture, $"{color:F}"));
    }

    [TestMethod]
    public void TryFormatCharsTest()
    {
        Core.Color color = Core.Color.FromArgb(255, 120, 13, 1);

        Span<char> buffer = stackalloc char[16];
        Assert.IsTrue(color.TryFormat(buffer, out int charsWritten));
        Assert.AreEqual("#FF780D01", buffer[..charsWritten].ToString());

        Assert.IsFalse(color.TryFormat(buffer[..8], out _));
        Assert.IsFalse(color.TryFormat(buffer, out _, "F", CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void TryFormatUtf8Test()
    {
        Core.Color color = new(1, 0.5f, 0.25f, 0);

        Span<byte> buffer = stackalloc byte[64];
        Assert.IsTrue(color.TryFormat(buffer, out int bytesWritten));
        Assert.AreEqual("#FF804000", Encoding.UTF8.GetString(buffer[..bytesWritten]));

        Assert.IsTrue(color.TryFormat(buffer, out bytesWritten, "F", CultureInfo.InvariantCulture));
        Assert.AreEqual("[A: 1, R: 0.5, G: 0.25, B: 0]", Encoding.UTF8.GetString(buffer[..bytesWritten]));

        Assert.IsFalse(color.TryFormat(buffer[..8], out _));
    }

    #endregion

    #region Parsing

    [TestMethod]
    public void ParseArgbTest() => Assert.AreEqual(Core.Color.FromArgb(10, 120, 13, 171), Core.Color.Parse("#0A780DAB"));

    [TestMethod]
    public void ParseRgbTest() => Assert.AreEqual(Core.Color.FromRgb(120, 13, 171), Core.Color.Parse("#780DAB"));

    [TestMethod]
    public void ParseWithoutHashTest()
    {
        Assert.AreEqual(Core.Color.FromArgb(10, 120, 13, 171), Core.Color.Parse("0A780DAB"));
        Assert.AreEqual(Core.Color.FromRgb(120, 13, 171), Core.Color.Parse("780DAB"));
    }

    [TestMethod]
    public void ParseLowerCaseTest() => Assert.AreEqual(Core.Color.FromArgb(10, 120, 13, 171), Core.Color.Parse("#0a780dab"));

    [TestMethod]
    public void ParseSpanTest() => Assert.AreEqual(Core.Color.FromRgb(120, 13, 171), Core.Color.Parse("x#780DABx".AsSpan()[1..^1]));

    [TestMethod]
    public void TryParseInvalidTest()
    {
        string[] invalid = [null, "", "#", "#12345", "#1234567", "#123456789", "##123456", "#GG0000", "#+12345", " #123456", "#123456 ", "#12 456"];

        foreach (string s in invalid)
        {
            Assert.IsFalse(Core.Color.TryParse(s, out Core.Color result), $"'{s}' was parsed");
            Assert.AreEqual(Core.Color.Transparent, result, $"'{s}' did not result in transparent");
        }
    }

    [TestMethod]
    public void ParseInvalidTest()
    {
        Assert.ThrowsExactly<FormatException>(() => Core.Color.Parse("#12345"));
        Assert.ThrowsExactly<FormatException>(() => Core.Color.Parse("#GG0000".AsSpan()));
        Assert.ThrowsExactly<ArgumentNullException>(() => Core.Color.Parse((string)null));
    }

    [TestMethod]
    public void ParseRoundTripTest()
    {
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            Core.Color color = Core.Color.FromArgb((byte)i, (byte)(255 - i), (byte)(i / 2), (byte)((i * 7) % 256));
            Assert.AreEqual(color, Core.Color.Parse(color.ToString()), $"{color} does not round-trip");
        }
    }

    [TestMethod]
    public void ParseGenericTest() => Assert.AreEqual(Core.Color.FromRgb(1, 2, 3), ParseGeneric<Core.Color>("#010203"));

    private static T ParseGeneric<T>(string s)
        where T : ISpanParsable<T>
        => T.Parse(s.AsSpan(), CultureInfo.InvariantCulture);

    #endregion

    #region Json

    [TestMethod]
    public void JsonWritesHexIfExactTest()
    {
        Assert.AreEqual("\"#0A780DAB\"", JsonSerializer.Serialize(Core.Color.FromArgb(10, 120, 13, 171)));
        Assert.AreEqual("\"#FFFF0000\"", JsonSerializer.Serialize(new Core.Color(1f, 1f, 0f, 0f)));
        Assert.AreEqual("\"#00000000\"", JsonSerializer.Serialize(default(Core.Color)));
    }

    [TestMethod]
    public void JsonWritesObjectIfNotExactTest()
        => Assert.AreEqual("{\"a\":1,\"r\":0.3,\"g\":0,\"b\":0.25}", JsonSerializer.Serialize(new Core.Color(1f, 0.3f, 0f, 0.25f)));

    [TestMethod]
    public void JsonRoundTripTest()
    {
        List<Core.Color> colors = [new Core.Color(1f, 0.3f, 0f, 0.25f), new Core.Color(0.123456f, 0.987654f, 1E-7f, 0.5f)];
        for (int i = 0; i <= byte.MaxValue; i++)
            colors.Add(Core.Color.FromArgb((byte)i, (byte)(255 - i), (byte)(i / 2), (byte)((i * 7) % 256)));

        foreach (Core.Color color in colors)
            Assert.AreEqual(color, JsonSerializer.Deserialize<Core.Color>(JsonSerializer.Serialize(color)), $"{color:F} does not round-trip");
    }

    [TestMethod]
    public void JsonReadTest()
    {
        Assert.AreEqual(Core.Color.FromRgb(120, 13, 171), JsonSerializer.Deserialize<Core.Color>("\"#780DAB\""));
        Assert.AreEqual(new Core.Color(1f, 0.5f, 0f, 0.25f), JsonSerializer.Deserialize<Core.Color>("{\"B\":0.25,\"G\":0,\"R\":0.5,\"A\":1}"));
        Assert.AreEqual(new Core.Color(1f, 1f, 0f, 0f), JsonSerializer.Deserialize<Core.Color>("{\"a\":2,\"r\":1.5,\"g\":-1,\"b\":0}"));
    }

    [TestMethod]
    public void JsonReadInArrayTest()
    {
        Core.Color[] colors = JsonSerializer.Deserialize<Core.Color[]>("[{\"a\":1,\"r\":0.5,\"g\":0,\"b\":0},\"#FF00FF00\"]");

        CollectionAssert.AreEqual(new[] { new Core.Color(1f, 0.5f, 0f, 0f), Core.Color.FromRgb(0, 255, 0) }, colors);
    }

    [TestMethod]
    public void JsonInvalidTest()
    {
        string[] invalid =
        [
            "\"#GG0000\"",
            "\"red\"",
            "42",
            "null",
            "[]",
            "{\"a\":1,\"r\":0,\"g\":0}",
            "{\"a\":1,\"r\":0,\"g\":0,\"b\":0,\"x\":0}",
            "{\"a\":1,\"r\":0,\"g\":0,\"b\":0,\"a\":1}",
            "{\"a\":1,\"r\":\"0\",\"g\":0,\"b\":0}"
        ];

        foreach (string json in invalid)
            Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<Core.Color>(json), json);
    }

    #endregion
}
