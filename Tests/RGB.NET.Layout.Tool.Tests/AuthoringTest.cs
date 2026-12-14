using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class AuthoringTest
{
    #region Tests

    [TestMethod]
    public void IdRangesTest()
    {
        CollectionAssert.AreEqual(new[] { "Mouse1", "Mouse10..Mouse19", "Mouse100..Mouse128" }, LedIdCatalog.List("mouse1").ToArray());
        CollectionAssert.AreEqual(new[] { "Keyboard_Escape" }, LedIdCatalog.List("Keyboard_Escape").ToArray());
        Assert.HasCount(128, LedIdCatalog.List("Fan", true).ToArray());
        Assert.IsEmpty(LedIdCatalog.List("Nothing").ToArray());
    }

    [TestMethod]
    public void FileNameTest()
    {
        // Like the file-system resolver looks for it
        Assert.AreEqual("K1-RGB - Pro.json", LayoutFiles.GetFileName("K1/RGB : Pro"));
        Assert.AreEqual("--.json", LayoutFiles.GetFileName(".."));
        Assert.ThrowsExactly<ArgumentException>(() => LayoutFiles.GetFileName(" "));
    }

    [TestMethod]
    public void IdRangesCoverAllIdsTest()
    {
        List<string> expanded = [];
        foreach (string entry in LedIdCatalog.List())
        {
            int separator = entry.IndexOf("..", StringComparison.Ordinal);
            if (separator < 0)
            {
                expanded.Add(entry);
                continue;
            }

            (string prefix, int first) = Split(entry[..separator]);
            (_, int last) = Split(entry[(separator + 2)..]);
            for (int i = first; i <= last; i++)
                expanded.Add(prefix + i);
        }

        CollectionAssert.AreEquivalent(Enum.GetNames<LedId>().Where(x => x != nameof(LedId.Invalid)).ToArray(), expanded);
        CollectionAssert.AreEqual(LedIdCatalog.Names.ToArray(), LedIdCatalog.List(expand: true).ToArray());

        static (string, int) Split(string name)
        {
            int index = name.Length;
            while (char.IsAsciiDigit(name[index - 1])) index--;
            return (name[..index], int.Parse(name[index..]));
        }
    }

    [TestMethod]
    public void SuggestTest()
    {
        Assert.AreEqual("Keyboard_Escape", LedIdCatalog.Suggest("Keyboard_Escap"));
        Assert.AreEqual("Keyboard_Escape", LedIdCatalog.Suggest("keyboard_escape"));
        Assert.IsNull(LedIdCatalog.Suggest("Something"));
    }

    [TestMethod]
    public void TableTest()
    {
        DeviceLayout layout = new()
        {
            Leds =
            [
                new LedLayout { Id = "Keyboard_A", X = -0.0001f, Y = 1.23456f, Width = 19.05f, Height = 19.05f },
                new LedLayout { Id = "Fan1", X = 100, Y = -5, Width = 8, Height = 8, Shape = Shape.Circle }
            ]
        };

        Assert.AreEqual("id\tx\ty\tw\th\tshape\nKeyboard_A\t0\t1.235\t19.05\t19.05\tRectangle\nFan1\t100\t-5\t8\t8\tCircle\n", LayoutInspector.ToTable(layout));
    }

    [TestMethod]
    public void DescribeUsbIdsTest()
    {
        Assert.IsNull(LayoutInspector.DescribeUsbIds(new DeviceLayout()));
        Assert.AreEqual("The layout fits the USB id 1532:0257.", LayoutInspector.DescribeUsbIds(new DeviceLayout { UsbIds = [new UsbId(0x1532, 0x0257)] }));
        Assert.AreEqual("The layout fits the USB ids 1532:0257, 046D:C33C.", LayoutInspector.DescribeUsbIds(new DeviceLayout { UsbIds = [new UsbId(0x1532, 0x0257), new UsbId(0x046D, 0xC33C)] }));
    }

    [TestMethod]
    public void CheckReportsInvalidUsbIdsTest()
    {
        LayoutCheckResult result = LayoutChecker.Check(Encoding.UTF8.GetBytes("""{ "format": 2, "usbIds": [ "1532:0257", "1532:257" ] }"""), "text");

        Assert.IsNull(result.Layout);
        LayoutProblem problem = result.Problems.Single();
        Assert.AreEqual((LayoutProblemSeverity.Error, 1, 41), (problem.Severity, problem.Line, problem.Position));
        Assert.StartsWith("'1532:257' in 'usbIds' is not a USB id.", problem.Message);
    }

    [TestMethod]
    public void SchemaTest()
    {
        Assert.AreEqual(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "DeviceLayout.v2.schema.json")), LayoutSchema.Text);
    }

    #endregion
}
