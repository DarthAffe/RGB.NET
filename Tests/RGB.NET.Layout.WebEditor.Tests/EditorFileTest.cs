using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class EditorFileTest
{
    #region Helper

    private static EditorFile Text(string text, string name = "file") => new(name, Encoding.UTF8.GetBytes(text));

    #endregion

    #region Tests

    [TestMethod]
    [DataRow(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }, "image/png")]
    [DataRow(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [DataRow(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "image/gif")]
    [DataRow(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    [DataRow(new byte[] { 0x42, 0x4D, 0 }, "image/bmp")]
    public void ImageTest(byte[] content, string type)
    {
        // Told by the content, not by the name
        EditorFile file = new("Key.json", content);
        Assert.AreEqual(type, file.GetImageType());
        Assert.AreEqual(EditorFileKind.Image, file.GetKind());
    }

    [TestMethod]
    public void SvgTest()
    {
        // SVG is XML, only the extension tells it apart from a layout
        Assert.AreEqual(EditorFileKind.Image, Text("<svg></svg>", "Key.SVG").GetKind());
        Assert.AreEqual("image/svg+xml", Text("<svg></svg>", "Key.SVG").GetImageType());
        Assert.AreEqual(EditorFileKind.Xml, Text("<svg></svg>", "Key.xml").GetKind());
    }

    [TestMethod]
    [DataRow("""{ "format": 2 }""", EditorFileKind.Json)]
    [DataRow("﻿  // A layout\n{ \"format\": 2 }", EditorFileKind.Json)]
    [DataRow("""<?xml version="1.0"?><Device />""", EditorFileKind.Xml)]
    [DataRow("""[["Esc", "F1"], ["Q"]]""", EditorFileKind.Kle)]
    [DataRow("""{ name: "Keyboard" }, ["Esc"]""", EditorFileKind.Kle)]
    [DataRow("""["Esc" """, EditorFileKind.Kle)]
    [DataRow("Hello", EditorFileKind.Unknown)]
    [DataRow(" \n", EditorFileKind.Unknown)]
    public void KindTest(string text, EditorFileKind kind)
    {
        Assert.AreEqual(kind, Text(text).GetKind());
        Assert.IsNull(Text(text).GetImageType());
    }

    [TestMethod]
    public void TextTest()
    {
        Assert.AreEqual("{ }", new EditorFile("file", new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)' ', (byte)'}' }).GetText());
        Assert.AreEqual("ä", Text("ä").GetText());
    }

    #endregion
}
