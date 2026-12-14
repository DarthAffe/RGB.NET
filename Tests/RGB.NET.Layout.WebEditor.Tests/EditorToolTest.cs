using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class EditorToolTest
{
    #region Tests

    [TestMethod]
    public void NewLedsKindTest()
    {
        // Every kind has its tool and back
        foreach (NewLedsKind kind in Enum.GetValues<NewLedsKind>())
            Assert.AreEqual(kind, kind.GetTool().GetNewLedsKind());

        Assert.IsNull(EditorTool.Select.GetNewLedsKind());
        Assert.IsNull(EditorTool.Pan.GetNewLedsKind());
        Assert.IsNull(EditorTool.Measure.GetNewLedsKind());
    }

    #endregion
}
