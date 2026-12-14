using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Misc;

[TestClass]
public class BitsetTest
{
    private static List<int> GetSetBits(ulong[] bits)
    {
        List<int> indices = [];
        for (int index = 0; index < (bits.Length * 64); index++)
            if (Bitset.IsSet(bits, index))
                indices.Add(index);

        return indices;
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 1)]
    [DataRow(64, 1)]
    [DataRow(65, 2)]
    [DataRow(128, 2)]
    public void WordCount(int bitCount, int expected) => Assert.AreEqual(expected, Bitset.GetWordCount(bitCount));

    [TestMethod]
    public void SetAndIsSetAcrossWords()
    {
        ulong[] bits = new ulong[3];

        Bitset.Set(bits, 0);
        Bitset.Set(bits, 63);
        Bitset.Set(bits, 64);
        Bitset.Set(bits, 130);

        Assert.IsTrue(Bitset.IsSet(bits, 63));
        Assert.IsTrue(Bitset.IsSet(bits, 64));
        Assert.IsFalse(Bitset.IsSet(bits, 65));
        Assert.AreEqual(4, Bitset.Count(bits));
        CollectionAssert.AreEqual(new[] { 0, 63, 64, 130 }, GetSetBits(bits));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(100)]
    [DataRow(128)]
    public void SetAllSetsExactlyTheRequestedBits(int bitCount)
    {
        ulong[] bits = [0, 0, ulong.MaxValue];

        Bitset.SetAll(bits, bitCount);

        Assert.AreEqual(bitCount, Bitset.Count(bits));
        Assert.AreEqual(bitCount > 0, Bitset.Any(bits));
        if (bitCount > 0)
            Assert.IsTrue(Bitset.IsSet(bits, bitCount - 1));
    }

    [TestMethod]
    public void OrMergesBits()
    {
        ulong[] destination = [0b0101, 0];
        ulong[] source = [0b0011, 1];

        Bitset.Or(destination, source);

        CollectionAssert.AreEqual(new ulong[] { 0b0111, 1 }, destination);
    }

    [TestMethod]
    public void EmptyBitsetHasNoBits()
    {
        ulong[] bits = new ulong[2];

        Assert.IsFalse(Bitset.Any(bits));
        Assert.IsEmpty(GetSetBits(bits));
        Assert.IsEmpty(GetSetBits([]));
    }
}
