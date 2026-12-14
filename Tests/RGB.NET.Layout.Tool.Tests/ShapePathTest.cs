using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class ShapePathTest
{
    #region Tests

    [TestMethod]
    [DataRow("M0,0 L1,0 L1,1 Z")]
    [DataRow("M 0,0 L0.15,1 0.85,1 L 1,0 Z")]
    [DataRow("M0.5236372947692871,-9.313225191043273E-10 L1,1 L0,1z")]
    [DataRow("M 0.43535,0.91509 c -0.083,-0.013 -0.1809,-0.0541 -0.24123,-0.11683 z")]
    [DataRow("M0,0 H1 V1 h-1 v-1 Z")]
    [DataRow("M0,0 Q0.5,1 1,0 T 2,0 Z")]
    [DataRow("M0,0 C0,1 1,1 1,0 S 2,-1 2,0 z")]
    [DataRow("M0.5,0 A0.5,0.5 0 1,1 0.5,1 A0.5,0.5 0 1 1 0.5,0 Z")]
    [DataRow("M0,0L1,0L1,1Z")]
    [DataRow("M.5.5L1,1 0,1z")]
    [DataRow("M0,0 a.5.5 0 111 0z")]
    [DataRow("M1,0 L0,0 L0,1 L1,1z M1,0.23 L0.9,0.17 L0.7,0.1 L1,0z")]
    public void ValidPathTest(string data)
    {
        Assert.IsTrue(ShapePath.TryParse(data, out ShapePath path, out string error), error);
        Assert.IsNotEmpty(path.Figures);
    }

    [TestMethod]
    [DataRow("", "empty")]
    [DataRow("   ", "empty")]
    [DataRow("L0,0 L1,1", "has to start with 'M'")]
    [DataRow("M0,0 L1", "'L' at position 6 needs 2 numbers")]
    [DataRow("M0,0 X1,1", "unknown command 'X' at position 6")]
    [DataRow("M0,0 L1,1 Z 1", "number after 'Z'")]
    [DataRow("M0,0 A1,1 0 2 0 1,1", "'A' at position 6 needs 7 numbers")]
    [DataRow("M0,0 L1,.", "needs 2 numbers")]
    public void InvalidPathTest(string data, string expected)
    {
        Assert.IsFalse(ShapePath.TryParse(data, out ShapePath path, out string error));
        Assert.IsNull(path);
        Assert.Contains(expected, error);
    }

    [TestMethod]
    public void ContainsTest()
    {
        Assert.IsTrue(ShapePath.TryParse("M0,0 L1,0 L1,1 L0,1 Z", out ShapePath square, out _));
        Assert.IsTrue(square.Contains(0.5, 0.5));
        Assert.IsFalse(square.Contains(1.5, 0.5));

        // The ISO enter has a notch at the bottom left
        Assert.IsTrue(ShapePath.TryParse("M0,0 L0,0.5 L0.16666666666,0.5 L0.16666666666,1 L1,1 L1,0 Z", out ShapePath enter, out _));
        Assert.IsTrue(enter.Contains(0.05, 0.25));
        Assert.IsFalse(enter.Contains(0.05, 0.75));
        Assert.IsTrue(enter.Contains(0.5, 0.75));

        // Even-odd, the inner figure is a hole
        Assert.IsTrue(ShapePath.TryParse("M0,0 L1,0 L1,1 L0,1 Z M0.25,0.25 L0.75,0.25 L0.75,0.75 L0.25,0.75 Z", out ShapePath frame, out _));
        Assert.IsFalse(frame.Contains(0.5, 0.5));
        Assert.IsTrue(frame.Contains(0.1, 0.5));

        // Arcs and curves are flattened
        Assert.IsTrue(ShapePath.TryParse("M0.5,0 A0.5,0.5 0 1,1 0.5,1 A0.5,0.5 0 1,1 0.5,0 Z", out ShapePath circle, out _));
        Assert.IsTrue(circle.Contains(0.5, 0.5));
        Assert.IsTrue(circle.Contains(0.9, 0.5));
        Assert.IsFalse(circle.Contains(0.05, 0.05));

        Assert.IsTrue(ShapePath.TryParse("M0,1 Q0.5,-1 1,1 Z", out ShapePath arch, out _));
        Assert.IsTrue(arch.Contains(0.5, 0.5));
        Assert.IsFalse(arch.Contains(0.1, 0.1));
    }

    [TestMethod]
    public void RelativeCommandsTest()
    {
        Assert.IsTrue(ShapePath.TryParse("m0.25,0.25 l0.5,0 l0,0.5 h-0.5 z m0.5,0.5 v0.1 h0.1 z", out ShapePath path, out _));

        Assert.HasCount(2, path.Figures);
        CollectionAssert.AreEqual(new (double, double)[] { (0.25, 0.25), (0.75, 0.25), (0.75, 0.75), (0.25, 0.75) }, path.Figures[0].ToArray());

        // After z the current point is the start of the figure
        CollectionAssert.AreEqual(new (double, double)[] { (0.75, 0.75), (0.75, 0.85), (0.85, 0.85) }, path.Figures[1].ToArray());
    }

    #endregion
}
