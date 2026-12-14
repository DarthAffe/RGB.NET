using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class ImageLibraryTest
{
    #region Tests

    [TestMethod]
    public void ResolveTest()
    {
        ImageLibrary images = new();
        Assert.IsNull(images.Add("Keys/Escape.png", "blob:1"));
        Assert.IsNull(images.Add("Device.png", "blob:2"));

        // The whole path, ignoring the case and the separators
        Assert.AreEqual("blob:1", images.Resolve("Keys/Escape.png"));
        Assert.AreEqual("blob:1", images.Resolve(@"keys\ESCAPE.png"));
        Assert.AreEqual("blob:1", images.Resolve("./Keys/Escape.png"));

        // Browsers only tell the names of the files
        Assert.AreEqual("blob:2", images.Resolve(@"Images\Keyboards\Device.png"));
        Assert.AreEqual("blob:1", images.Resolve("Other/Escape.png"));

        Assert.IsNull(images.Resolve("Enter.png"));
        Assert.IsNull(images.Resolve(null));
        Assert.IsNull(images.Resolve(" "));
        Assert.AreEqual(2, images.Count);
    }

    [TestMethod]
    public void ReplaceTest()
    {
        ImageLibrary images = new();
        images.Add("Keys/Escape.png", "blob:1");
        images.Add("Other/Escape.png", "blob:2");

        // The last image of a name wins for paths that are not opened
        Assert.AreEqual("blob:2", images.Resolve("Escape.png"));
        Assert.AreEqual("blob:1", images.Resolve("Keys/Escape.png"));

        Assert.AreEqual("blob:1", images.Add(@"keys\escape.png", "blob:3"));
        Assert.AreEqual("blob:3", images.Resolve("Keys/Escape.png"));
        CollectionAssert.AreEqual(new[] { "Keys/Escape.png", "Other/Escape.png" }, images.Paths.ToArray());

        CollectionAssert.AreEquivalent(new[] { "blob:2", "blob:3" }, images.Clear().ToArray());
        Assert.AreEqual(0, images.Count);
        Assert.IsNull(images.Resolve("Escape.png"));
    }

    #endregion
}
