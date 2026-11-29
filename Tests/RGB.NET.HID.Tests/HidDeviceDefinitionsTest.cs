using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.HID.Tests;

[TestClass]
public class HidDeviceDefinitionsTest
{
    private const int VENDOR = 0x1234;
    private const int OTHER_VENDOR = 0x4321;

    private static HidDeviceDefinition<int> Definition(int vendorId, int productId, string model = "Test", int data = 0)
        => new(vendorId, productId, RGBDeviceType.Keyboard, model, "Keyboard", data);

    [TestMethod]
    public void TryGetFindsDefinitionByVendorAndProduct()
    {
        HidDeviceDefinition<int> definition = Definition(VENDOR, 0x0001);
        HidDeviceDefinitions<int> definitions = new([definition, Definition(VENDOR, 0x0002)]);

        Assert.IsTrue(definitions.TryGet(VENDOR, 0x0001, out HidDeviceDefinition<int> result));
        Assert.AreSame(definition, result);
    }

    [TestMethod]
    public void TryGetDistinguishesVendors()
    {
        HidDeviceDefinitions<int> definitions = new([Definition(VENDOR, 0x0001, data: 1), Definition(OTHER_VENDOR, 0x0001, data: 2)]);

        Assert.IsTrue(definitions.TryGet(VENDOR, 0x0001, out HidDeviceDefinition<int> first));
        Assert.IsTrue(definitions.TryGet(OTHER_VENDOR, 0x0001, out HidDeviceDefinition<int> second));
        Assert.AreEqual(1, first.ProviderData);
        Assert.AreEqual(2, second.ProviderData);
    }

    [TestMethod]
    public void TryGetReturnsFalseForUnknownDevices()
    {
        HidDeviceDefinitions<int> definitions = new([Definition(VENDOR, 0x0001)]);

        Assert.IsFalse(definitions.TryGet(VENDOR, 0x0002, out HidDeviceDefinition<int> result));
        Assert.IsNull(result);
        Assert.IsFalse(definitions.TryGet(OTHER_VENDOR, 0x0001, out _));
    }

    [TestMethod]
    public void DuplicateDefinitionsThrow()
        => Assert.ThrowsExactly<ArgumentException>(() => new HidDeviceDefinitions<int>([Definition(VENDOR, 0x0001), Definition(VENDOR, 0x0001, "Other")]));

    [TestMethod]
    public void EmptyDefinitionsAreAllowed()
    {
        HidDeviceDefinitions<int> definitions = new([]);

        Assert.AreEqual(0, definitions.Count);
        Assert.IsFalse(definitions.TryGet(VENDOR, 0x0001, out _));
    }

    [TestMethod]
    public void EnumeratesAllDefinitions()
    {
        HidDeviceDefinition<int>[] source = [Definition(VENDOR, 0x0001), Definition(VENDOR, 0x0002), Definition(OTHER_VENDOR, 0x0001)];
        HidDeviceDefinitions<int> definitions = new(source);

        Assert.AreEqual(3, definitions.Count);
        CollectionAssert.AreEquivalent(source, definitions.ToArray());
    }

    [TestMethod]
    public void WithAddsDefinitionsAndKeepsTheOriginal()
    {
        HidDeviceDefinitions<int> definitions = new([Definition(VENDOR, 0x0001)]);

        HidDeviceDefinitions<int> extended = definitions.With([Definition(VENDOR, 0x0002)]);

        Assert.AreEqual(2, extended.Count);
        Assert.IsTrue(extended.TryGet(VENDOR, 0x0001, out _));
        Assert.IsTrue(extended.TryGet(VENDOR, 0x0002, out _));
        Assert.AreEqual(1, definitions.Count);
        Assert.IsFalse(definitions.TryGet(VENDOR, 0x0002, out _));
    }

    [TestMethod]
    public void WithReplacesExistingDefinitions()
    {
        HidDeviceDefinitions<int> definitions = new([Definition(VENDOR, 0x0001, "Old")]);

        HidDeviceDefinitions<int> extended = definitions.With([Definition(VENDOR, 0x0001, "New")]);

        Assert.AreEqual(1, extended.Count);
        Assert.IsTrue(extended.TryGet(VENDOR, 0x0001, out HidDeviceDefinition<int> result));
        Assert.AreEqual("New", result.Model);
    }

    [TestMethod]
    public void WithUsesTheLastOfDuplicateAdditions()
    {
        HidDeviceDefinitions<int> definitions = new([]);

        HidDeviceDefinitions<int> extended = definitions.With([Definition(VENDOR, 0x0001, "First"), Definition(VENDOR, 0x0001, "Second")]);

        Assert.IsTrue(extended.TryGet(VENDOR, 0x0001, out HidDeviceDefinition<int> result));
        Assert.AreEqual("Second", result.Model);
    }
}
