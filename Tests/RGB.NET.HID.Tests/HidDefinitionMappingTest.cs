using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.HID.Tests;

[TestClass]
public class HidDefinitionMappingTest
{
    #region Constants

    private static readonly LedMapping<int> KEYBOARD = new LedMapping<int> { { LedId.Keyboard_Escape, 1 }, { LedId.Keyboard_F1, 2 } }.Freeze();

    private static readonly Dictionary<string, LedMapping<int>> MAPPINGS = new() { ["Keyboard"] = KEYBOARD };

    #endregion

    #region Helper

    private sealed record TestData(LedMapping<int> Mapping, bool IsWireless);

    private static TestData ReadData(HidDefinitionProperties properties)
        => new(properties.GetMapping("ledMapping", MAPPINGS, static (HidDefinitionValue value, out int key) => value.TryGetInt32(out key) && (key >= 0)),
               properties.GetBoolean("wireless", false));

    private static string File(string device) => $$"""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Keyboard", "model": "Test", {{device}} } ] }""";

    private static TestData Load(string device)
    {
        HidDeviceDefinitions<TestData> definitions = HidDeviceDefinitionsLoader.Load(new MemoryStream(Encoding.UTF8.GetBytes(File(device))), ReadData, "test.json");
        Assert.IsTrue(definitions.TryGet(1, 1, out HidDeviceDefinition<TestData> definition));
        return definition.ProviderData;
    }

    #endregion

    #region Tests

    [TestMethod]
    public void AMappingIsReadByItsName()
        => Assert.AreSame(KEYBOARD, Load(""" "ledMapping": "Keyboard" """).Mapping);

    [TestMethod]
    public void AMappingIsReadInline()
    {
        LedMapping<int> mapping = Load(""" "ledMapping": { "Keyboard_A": 4, "keyboard_b": "0x05", "MOUSE1": 0, } """).Mapping;

        Assert.IsTrue(mapping.IsFrozen);
        CollectionAssert.AreEqual(new[] { (LedId.Keyboard_A, 4), (LedId.Keyboard_B, 5), (LedId.Mouse1, 0) }, mapping.ToArray());
    }

    [TestMethod]
    public void BoolsAreRead()
    {
        Assert.IsTrue(Load(""" "ledMapping": "Keyboard", "wireless": true """).IsWireless);
        Assert.IsFalse(Load(""" "ledMapping": "Keyboard", "wireless": false """).IsWireless);
        Assert.IsFalse(Load(""" "ledMapping": "Keyboard" """).IsWireless);
    }

    [TestMethod]
    [DataRow(""" "ledMapping": { "Keyboard_Nope": 1 } """, "\"Keyboard_Nope\"", "'Keyboard_Nope' is not a LED id.")]
    [DataRow(""" "ledMapping": { "Invalid": 1 } """, "\"Invalid\"", "'Invalid' is not a LED id.")]
    [DataRow(""" "ledMapping": { "1": 1 } """, "\"1\"", "'1' is not a LED id.")]
    [DataRow(""" "ledMapping": { "Keyboard_A": -1 } """, "-1", "'-1' is not a valid key for 'Keyboard_A'.")]
    [DataRow(""" "ledMapping": { "Keyboard_A": "A" } """, "\"A\"", "'A' is not a valid key for 'Keyboard_A'.")]
    [DataRow(""" "ledMapping": { "Keyboard_A": 1, "keyboard_a": 2 } """, "\"keyboard_a\"", "The LED id 'Keyboard_A' is mapped more than once.")]
    [DataRow(""" "ledMapping": { "Keyboard_A": 1, "Keyboard_A": 2 } """, "\"Keyboard_A\": 2", "The property 'Keyboard_A' is defined more than once.")]
    [DataRow(""" "ledMapping": { "Keyboard_A": 1, "Keyboard_B": "0x01" } """, "\"0x01\"", "The key '0x01' is mapped more than once.")]
    [DataRow(""" "ledMapping": { "Keyboard_A": { "x": 1 } } """, "{ \"x\"", "'Keyboard_A' has to be a string or a number.")]
    [DataRow(""" "ledMapping": { } """, "{ }", "'ledMapping' has to map at least one LED.")]
    [DataRow(""" "ledMapping": 1 """, "1  }","'ledMapping' has to be the name of a led mapping or an object mapping LED ids to keys.")]
    [DataRow(""" "ledMapping": "Mouse" """, "\"Mouse\"", "'Mouse' is not a known value of 'ledMapping'. Known values are: Keyboard.")]
    [DataRow(""" "ledMapping": "Keyboard", "wireless": "yes" """, "\"yes\"", "'wireless' has to be true or false.")]
    [DataRow(""" "ledMapping": "Keyboard", "wireless": [] """, "[]", "'wireless' has to be a string, a number, a bool or an object.")]
    [DataRow(""" "ledMapping": "Keyboard", "extra": { "a": 1 } """, "\"extra\"", "Unknown property 'extra'.")]
    public void ErrorsHaveTheirLocation(string device, string marker, string message)
    {
        string json = File(device);
        HidDefinitionError error = Assert.ThrowsExactly<HidDefinitionException>(() => Load(device)).Error;

        StringAssert.Contains(error.Message, message);
        Assert.AreEqual("test.json", error.Source);
        Assert.AreEqual(1, error.Line, error.ToString());
        Assert.AreEqual(json.LastIndexOf(marker, StringComparison.Ordinal) + 1, error.Position, error.ToString());
    }

    #endregion
}
