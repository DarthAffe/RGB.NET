using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class LedSetSignatureTest
{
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

    #endregion
}
