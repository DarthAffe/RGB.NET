using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Leds;

[TestClass]
public class LedIdTest
{
    [TestMethod]
    [DataRow("Chassis", 0x00F00000)]
    [DataRow("Furniture", 0x01000000)]
    [DataRow("Wearable", 0x01100000)]
    [DataRow("Art", 0x01200000)]
    public void RangeHas128Ids(string name, int start)
    {
        for (int i = 1; i <= 128; i++)
            Assert.AreEqual((LedId)(start + i), Enum.Parse<LedId>($"{name}{i}"), $"{name}{i}");

        Assert.IsFalse(Enum.TryParse($"{name}129", out LedId _));
    }

    [TestMethod]
    public void RangesDontOverlap()
    {
        // Keyboard_Escape and Keyboard_Custom1 belong to Keyboard, LedStripe12 to LedStripe
        List<(string Name, int First, int Last)> ranges = [.. Enum.GetNames<LedId>()
                                                                  .Where(name => name is not (nameof(LedId.Invalid) or nameof(LedId.Logo)))
                                                                  .GroupBy(name => name.Split('_')[0].TrimEnd("0123456789".ToCharArray()))
                                                                  .Select(group => (group.Key,
                                                                                    group.Min(name => (int)Enum.Parse<LedId>(name)),
                                                                                    group.Max(name => (int)Enum.Parse<LedId>(name))))
                                                                  .OrderBy(range => range.Item2)];

        Assert.IsGreaterThan(20, ranges.Count);
        for (int i = 1; i < ranges.Count; i++)
            Assert.IsGreaterThan(ranges[i - 1].Last, ranges[i].First, $"{ranges[i - 1].Name} and {ranges[i].Name} overlap");
    }
}
