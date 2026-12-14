using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.ColorCorrection;

[TestClass]
public class ColorCorrectionCollectionTest
{
    #region Test Types

    private sealed class MultiplyCorrection(float factor) : IColorCorrection
    {
        public void Apply(in ColorCorrectionContext context, Span<Core.Color> colors) => colors.Multiply(factor);
    }

    private sealed class AddRedCorrection(float value) : IColorCorrection
    {
        public void Apply(in ColorCorrectionContext context, Span<Core.Color> colors)
        {
            foreach (ref Core.Color color in colors)
                color = new Core.Color(color.A, color.R + value, color.G, color.B);
        }
    }

    private sealed class CallbackCorrection(Action action) : IColorCorrection
    {
        public void Apply(in ColorCorrectionContext context, Span<Core.Color> colors) => action();
    }

    private sealed class ContextCorrection : IColorCorrection
    {
        public IRGBDevice Device { get; private set; }
        public Led[] Leds { get; private set; }

        public void Apply(in ColorCorrectionContext context, Span<Core.Color> colors)
        {
            Device = context.Device;
            Leds = context.Leds.ToArray();
        }
    }

    #endregion

    #region Methods

    private static void Apply(ColorCorrectionCollection corrections, Core.Color[] colors)
    {
        TestDevice device = TestDevice.CreateRow(colors.Length);
        corrections.Apply(new ColorCorrectionContext(device, device.Leds.AsSpan()), colors);
    }

    #endregion

    #region Tests

    [TestMethod]
    public void EmptyCollectionKeepsColors()
    {
        ColorCorrectionCollection corrections = [];
        Core.Color[] colors = [new(1, 0.5f, 0.25f, 0.75f)];

        Apply(corrections, colors);

        Assert.AreEqual(new Core.Color(1, 0.5f, 0.25f, 0.75f), colors[0]);
    }

    [TestMethod]
    public void CorrectionsAreAppliedInOrder()
    {
        ColorCorrectionCollection corrections = [new AddRedCorrection(0.2f), new MultiplyCorrection(0.5f)];
        Core.Color[] colors = [new(1, 0.2f, 0, 0), new(1, 0.6f, 0, 0)];

        Apply(corrections, colors);

        Assert.IsTrue(colors[0].IsCloseTo(new Core.Color(1, 0.2f, 0, 0)));
        Assert.IsTrue(colors[1].IsCloseTo(new Core.Color(1, 0.4f, 0, 0)));
    }

    [TestMethod]
    public void CorrectionsGetTheDeviceAndItsLeds()
    {
        TestDevice device = TestDevice.CreateRow(3);
        ContextCorrection correction = new();
        ColorCorrectionCollection corrections = [correction];

        corrections.Apply(new ColorCorrectionContext(device, device.Leds.AsSpan()), new Core.Color[3]);

        Assert.AreSame(device, correction.Device);
        CollectionAssert.AreEqual(device.Leds.AsSpan().ToArray(), correction.Leds);
    }

    [TestMethod]
    public void ContextNeedsADevice() => Assert.ThrowsExactly<ArgumentNullException>(() => new ColorCorrectionContext(null!, []));

    [TestMethod]
    public void AddRemoveAndClear()
    {
        MultiplyCorrection correction1 = new(0.5f);
        MultiplyCorrection correction2 = new(0.5f);
        ColorCorrectionCollection corrections = [correction1, correction2];

        Assert.HasCount(2, corrections);
        Assert.IsTrue(corrections.Remove(correction1));
        Assert.IsFalse(corrections.Remove(correction1));
        Assert.IsFalse(corrections.Contains(correction1));
        Assert.IsTrue(corrections.Contains(correction2));

        corrections.Clear();
        Assert.IsEmpty(corrections);
    }

    [TestMethod]
    public void AddingNullThrows() => Assert.ThrowsExactly<ArgumentNullException>(() => new ColorCorrectionCollection().Add(null!));

    [TestMethod]
    public void EnumerationIsNotAffectedByChanges()
    {
        MultiplyCorrection correction1 = new(1);
        MultiplyCorrection correction2 = new(1);
        ColorCorrectionCollection corrections = [correction1, correction2];
        List<IColorCorrection> enumerated = [];

        foreach (IColorCorrection correction in corrections)
        {
            enumerated.Add(correction);
            corrections.Clear();
        }

        CollectionAssert.AreEqual(new IColorCorrection[] { correction1, correction2 }, enumerated);
    }

    [TestMethod]
    public void ApplyUsesTheSnapshotItStartedWith()
    {
        ColorCorrectionCollection corrections = [];
        MultiplyCorrection halve = new(0.5f);
        corrections.Add(new CallbackCorrection(() => corrections.Add(halve)));
        Core.Color[] colors = [new(1f, 1, 1, 1)];

        Apply(corrections, colors);
        Assert.AreEqual(new Core.Color(1f, 1, 1, 1), colors[0]);
        Assert.HasCount(2, corrections);

        Apply(corrections, colors);
        Assert.AreEqual(new Core.Color(1, 0.5f, 0.5f, 0.5f), colors[0]);
    }

    #endregion
}
