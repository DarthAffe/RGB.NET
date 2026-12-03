using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class LedSetSignatureTest
{
    #region Helper

    private static LedSetSignature Of(params (LedId id, int key)[] leds)
    {
        LedMapping<int> mapping = new();
        foreach ((LedId id, int key) in leds)
            mapping.Add(id, key);

        return LedSetSignature.From(mapping);
    }

    #endregion

    #region Tests

    [TestMethod]
    public void SameLedsInAnyOrderAreEqual()
        => Assert.AreEqual(LedSetSignature.From(LedId.Keyboard_A, LedId.Keyboard_B, LedId.Mouse1),
                           LedSetSignature.From(LedId.Mouse1, LedId.Keyboard_A, LedId.Keyboard_B));

    [TestMethod]
    public void DifferentLedsAreNotEqual()
    {
        Assert.AreNotEqual(LedSetSignature.From(LedId.Keyboard_A, LedId.Keyboard_B), LedSetSignature.From(LedId.Keyboard_A, LedId.Keyboard_C));
        Assert.AreNotEqual(LedSetSignature.From(LedId.Keyboard_A, LedId.Keyboard_B), LedSetSignature.From(LedId.Keyboard_A));
    }

    [TestMethod]
    public void CountIsTheNumberOfLeds()
    {
        Assert.AreEqual(3, LedSetSignature.From(LedId.LedStripe1, LedId.LedStripe2, LedId.LedStripe3).Count);
        Assert.AreEqual(0, LedSetSignature.From().Count);
    }

    [TestMethod]
    public void TheKeysArePartOfTheSignatureOfAMapping()
    {
        LedSetSignature signature = Of((LedId.Keyboard_A, 1), (LedId.Keyboard_B, 2));

        Assert.AreEqual(2, signature.Count);
        Assert.AreEqual(signature, Of((LedId.Keyboard_B, 2), (LedId.Keyboard_A, 1)));
        Assert.AreNotEqual(signature, Of((LedId.Keyboard_A, 2), (LedId.Keyboard_B, 1)));
        Assert.AreNotEqual(signature, Of((LedId.Keyboard_A, 1), (LedId.Keyboard_B, 3)));
        Assert.AreNotEqual(signature, Of((LedId.Keyboard_A, 1), (LedId.Keyboard_C, 2)));
    }

    #endregion
}
