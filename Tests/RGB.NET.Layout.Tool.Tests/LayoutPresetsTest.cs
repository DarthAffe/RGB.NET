using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Json.Schema;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class LayoutPresetsTest
{
    #region Constants

    private static readonly JsonSchema SCHEMA = JsonSchema.FromText(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "DeviceLayout.v2.schema.json")));

    #endregion

    #region Helper

    private static DeviceLayout Load(string text) => DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(text)));

    #endregion

    #region Tests

    [TestMethod]
    [DataRow("keyboard", RGBDeviceType.Keyboard, 104, 105)]
    [DataRow("keyboard-tkl", RGBDeviceType.Keyboard, 87, 88)]
    [DataRow("keyboard-60", RGBDeviceType.Keyboard, 61, 62)]
    [DataRow("mouse", RGBDeviceType.Mouse, 6, 6)]
    [DataRow("strip", RGBDeviceType.LedStripe, 30, 30)]
    [DataRow("fan", RGBDeviceType.Fan, 12, 12)]
    [DataRow("matrix", RGBDeviceType.LedMatrix, 64, 64)]
    [DataRow("generic", RGBDeviceType.Unknown, 4, 4)]
    public void PresetTest(string name, RGBDeviceType type, int leds, int isoLeds)
    {
        Assert.IsTrue(LayoutPresets.TryGet(name, out LayoutPreset preset));
        Assert.AreEqual(name, preset.Name);
        Assert.AreEqual(type, preset.Type);
        Assert.IsFalse(string.IsNullOrWhiteSpace(preset.Description));
        Assert.StartsWith("//", preset.Text, "The presets explain how to fit them in a comment.");

        LayoutCheckResult result = LayoutChecker.Check(Encoding.UTF8.GetBytes(preset.Text), name);
        Assert.IsEmpty(result.Problems, string.Join(Environment.NewLine, result.Problems));
        Assert.IsNotNull(result.Layout);
        Assert.HasCount(leds, result.Layout.Leds);
        Assert.HasCount(isoLeds, result.Layout.GetVariant(KeyboardLayoutType.ISO).Leds);
    }

    [TestMethod]
    public void AllPresetsTest()
    {
        CollectionAssert.AreEqual(new[] { "keyboard", "keyboard-tkl", "keyboard-60", "mouse", "strip", "fan", "matrix", "generic" }, LayoutPresets.All.Select(x => x.Name).ToArray());

        foreach (LayoutPreset preset in LayoutPresets.All)
            Assert.IsTrue(SCHEMA.Evaluate(JsonDocument.Parse(preset.Text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }).RootElement).IsValid,
                          $"The preset '{preset.Name}' does not match the schema.");
    }

    [TestMethod]
    public void TryGetTest()
    {
        Assert.IsTrue(LayoutPresets.TryGet("Keyboard-TKL", out LayoutPreset preset));
        Assert.AreEqual("keyboard-tkl", preset.Name);
        Assert.IsFalse(LayoutPresets.TryGet("keyboard-40", out _));
    }

    [TestMethod]
    public void CreateTest()
    {
        Assert.IsTrue(LayoutPresets.TryGet("keyboard", out LayoutPreset preset));
        Assert.AreSame(preset.Text, preset.Create());

        DeviceLayout placeholder = Load(preset.Text);
        Assert.AreEqual("Full-size keyboard", placeholder.Name);
        Assert.AreEqual("Vendor", placeholder.Vendor);
        Assert.AreEqual("Model", placeholder.Model);

        string text = preset.Create("Vendör \"Name\"", "K1/RGB \\ Pro");
        DeviceLayout layout = Load(text);
        Assert.AreEqual("Vendör \"Name\" K1/RGB \\ Pro", layout.Name);
        Assert.AreEqual("Vendör \"Name\"", layout.Vendor);
        Assert.AreEqual("K1/RGB \\ Pro", layout.Model);
        Assert.AreEqual(placeholder.Description, layout.Description);
        Assert.Contains("\"vendor\": \"Vendör \\\"Name\\\"\",", text);

        // Only the values change, the comments stay
        string[] comments = [.. preset.Text.Split('\n').Where(x => x.TrimStart().StartsWith("//", StringComparison.Ordinal))];
        CollectionAssert.AreEqual(comments, text.Split('\n').Where(x => x.TrimStart().StartsWith("//", StringComparison.Ordinal)).ToArray());
        Assert.AreEqual(preset.Text.Split('\n').Length, text.Split('\n').Length);

        DeviceLayout model = Load(preset.Create(model: "K1"));
        Assert.AreEqual("K1", model.Name);
        Assert.AreEqual("Vendor", model.Vendor);
        Assert.AreEqual("K1", model.Model);

        // The vendor is named once
        Assert.AreEqual("Vendor K1 Pro", Load(preset.Create("Vendor", "Vendor K1 Pro")).Name);
        Assert.AreEqual("vendor K1", Load(preset.Create("Vendor", "vendor K1")).Name);
        Assert.AreEqual("Vendor VendorK1", Load(preset.Create("Vendor", "VendorK1")).Name);
    }

    #endregion
}
