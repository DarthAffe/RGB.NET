using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Leds;

[TestClass]
public class LedMappingTest
{
    [TestMethod]
    public void LookupInBothDirections()
    {
        LedMapping<int> mapping = new()
        {
            { LedId.Keyboard_A, 1 },
            { LedId.Keyboard_B, 2 }
        };

        Assert.AreEqual(2, mapping.Count);
        Assert.AreEqual(1, mapping[LedId.Keyboard_A]);
        Assert.AreEqual(LedId.Keyboard_B, mapping[2]);
        Assert.IsTrue(mapping.TryGetValue(LedId.Keyboard_B, out int key));
        Assert.AreEqual(2, key);
        Assert.IsTrue(mapping.TryGetValue(1, out LedId ledId));
        Assert.AreEqual(LedId.Keyboard_A, ledId);
        Assert.IsFalse(mapping.TryGetValue(LedId.Keyboard_C, out _));
        Assert.IsFalse(mapping.Contains(3));
    }

    [TestMethod]
    public void SettingAMappedLedIdRemovesTheOldIdentifier()
    {
        LedMapping<int> mapping = new() { { LedId.Keyboard_A, 1 } };

        mapping[LedId.Keyboard_A] = 2;

        Assert.AreEqual(1, mapping.Count);
        Assert.AreEqual(2, mapping[LedId.Keyboard_A]);
        Assert.IsFalse(mapping.Contains(1));
        CollectionAssert.AreEquivalent(new[] { 2 }, mapping.Mappings.ToArray());
    }

    [TestMethod]
    public void SettingAMappedIdentifierRemovesTheOldLedId()
    {
        LedMapping<int> mapping = new()
        {
            { LedId.Keyboard_A, 1 },
            { LedId.Keyboard_B, 2 }
        };

        mapping[LedId.Keyboard_A] = 2;

        Assert.AreEqual(1, mapping.Count);
        Assert.AreEqual(LedId.Keyboard_A, mapping[2]);
        Assert.IsFalse(mapping.Contains(LedId.Keyboard_B));
        Assert.IsFalse(mapping.Contains(1));
        CollectionAssert.AreEquivalent(new[] { LedId.Keyboard_A }, mapping.LedIds.ToArray());
    }

    [TestMethod]
    public void SettingByIdentifierKeepsBothSidesInSync()
    {
        LedMapping<int> mapping = new()
        {
            { LedId.Keyboard_A, 1 },
            { LedId.Keyboard_B, 2 }
        };

        mapping[1] = LedId.Keyboard_B;

        Assert.AreEqual(1, mapping.Count);
        Assert.AreEqual(1, mapping[LedId.Keyboard_B]);
        Assert.IsFalse(mapping.Contains(LedId.Keyboard_A));
        Assert.IsFalse(mapping.Contains(2));
    }

    [TestMethod]
    public void AddRejectsDuplicatesOnBothSidesWithoutChanges()
    {
        LedMapping<int> mapping = new() { { LedId.Keyboard_A, 1 } };

        Assert.ThrowsExactly<ArgumentException>(() => mapping.Add(LedId.Keyboard_A, 2));
        Assert.ThrowsExactly<ArgumentException>(() => mapping.Add(LedId.Keyboard_B, 1));

        Assert.AreEqual(1, mapping.Count);
        Assert.IsFalse(mapping.Contains(2));
        Assert.IsFalse(mapping.Contains(LedId.Keyboard_B));
    }

    [TestMethod]
    public void RemoveRemovesBothSides()
    {
        LedMapping<int> mapping = new()
        {
            { LedId.Keyboard_A, 1 },
            { LedId.Keyboard_B, 2 }
        };

        Assert.IsTrue(mapping.Remove(LedId.Keyboard_A));
        Assert.IsTrue(mapping.Remove(2));
        Assert.IsFalse(mapping.Remove(LedId.Keyboard_A));
        Assert.IsFalse(mapping.Remove(2));

        Assert.AreEqual(0, mapping.Count);
        Assert.IsFalse(mapping.Contains(1));
        Assert.IsFalse(mapping.Contains(LedId.Keyboard_B));
    }

    [TestMethod]
    public void FreezeKeepsTheEntries()
    {
        LedMapping<int> mapping = new()
        {
            { LedId.Keyboard_A, 1 },
            { LedId.Keyboard_B, 2 }
        };

        Assert.AreSame(mapping, mapping.Freeze());
        Assert.AreSame(mapping, mapping.Freeze());

        Assert.IsTrue(mapping.IsFrozen);
        Assert.AreEqual(2, mapping.Count);
        Assert.AreEqual(2, mapping[LedId.Keyboard_B]);
        Assert.AreEqual(LedId.Keyboard_A, mapping[1]);
        Assert.IsTrue(mapping.TryGetValue(LedId.Keyboard_A, out int key));
        Assert.AreEqual(1, key);
        Assert.IsTrue(mapping.Contains(2));
        CollectionAssert.AreEquivalent(new[] { (LedId.Keyboard_A, 1), (LedId.Keyboard_B, 2) }, mapping.ToArray());
        CollectionAssert.AreEquivalent(new[] { LedId.Keyboard_A, LedId.Keyboard_B }, mapping.LedIds.ToArray());
        CollectionAssert.AreEquivalent(new[] { 1, 2 }, mapping.Mappings.ToArray());
    }

    [TestMethod]
    public void TheOrderOfTheEntriesIsKept()
    {
        LedMapping<int> mapping = [];
        for (int i = 0; i < 64; i++)
            mapping.Add(LedId.Keyboard_Custom64 - i, i);

        // Setting a mapped led id keeps its position, a new one is added at the end, removing doesn't change the order of the others
        mapping[LedId.Keyboard_Custom64] = 64;
        mapping[LedId.Keyboard_Escape] = 100;
        mapping.Remove(1);

        (LedId, int)[] expected = [(LedId.Keyboard_Custom64, 64), .. Enumerable.Range(2, 62).Select(i => (LedId.Keyboard_Custom64 - i, i)), (LedId.Keyboard_Escape, 100)];

        CollectionAssert.AreEqual(expected, mapping.ToArray());
        CollectionAssert.AreEqual(expected.Select(x => x.Item1).ToArray(), mapping.LedIds.ToArray());
        CollectionAssert.AreEqual(expected.Select(x => x.Item2).ToArray(), mapping.Mappings.ToArray());

        mapping.Freeze();

        CollectionAssert.AreEqual(expected, mapping.ToArray());
        CollectionAssert.AreEqual(expected.Select(x => x.Item1).ToArray(), mapping.LedIds.ToArray());
        CollectionAssert.AreEqual(expected.Select(x => x.Item2).ToArray(), mapping.Mappings.ToArray());
    }

    [TestMethod]
    public void FrozenMappingCantBeChanged()
    {
        LedMapping<int> mapping = new LedMapping<int> { { LedId.Keyboard_A, 1 } }.Freeze();

        Assert.ThrowsExactly<InvalidOperationException>(() => mapping.Add(LedId.Keyboard_B, 2));
        Assert.ThrowsExactly<InvalidOperationException>(() => mapping[LedId.Keyboard_A] = 2);
        Assert.ThrowsExactly<InvalidOperationException>(() => mapping[2] = LedId.Keyboard_B);
        Assert.ThrowsExactly<InvalidOperationException>(() => mapping.Remove(LedId.Keyboard_A));
        Assert.ThrowsExactly<InvalidOperationException>(() => mapping.Remove(1));
        Assert.ThrowsExactly<InvalidOperationException>(() => mapping.Clear());

        Assert.AreEqual(1, mapping[LedId.Keyboard_A]);
    }

    [TestMethod]
    public void EmptyIsFrozen()
    {
        Assert.IsTrue(LedMapping<int>.Empty.IsFrozen);
        Assert.AreEqual(0, LedMapping<int>.Empty.Count);
        Assert.ThrowsExactly<InvalidOperationException>(() => LedMapping<int>.Empty.Add(LedId.Keyboard_A, 1));
    }
}
