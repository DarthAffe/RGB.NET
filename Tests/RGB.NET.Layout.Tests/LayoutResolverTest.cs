using System;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Layout.Tests;

[TestClass]
public class LayoutResolverTest
{
    #region Properties & Fields

    private string _root;

    #endregion

    #region Setup

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), $"RGB.NET.Layout.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_root, true);

    #endregion

    #region Helper

    private string WriteLayout(string relativePath, string name, DateTime? lastWriteTime = null)
    {
        string path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, $"<Device><Name>{name}</Name></Device>");
        if (lastWriteTime != null)
            File.SetLastWriteTimeUtc(path, lastWriteTime.Value);

        return path;
    }

    private string WriteJsonLayout(string relativePath, string name, string model = null, string[] models = null, DateTime? lastWriteTime = null, string[] usbIds = null)
    {
        string path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path));

        string modelProperty = model != null ? $", \"model\": \"{model}\"" : "";
        string modelsProperty = models != null ? $", \"models\": [ {string.Join(", ", models.Select(x => $"\"{x}\""))} ]" : "";
        string usbIdsProperty = usbIds != null ? $", \"usbIds\": [ {string.Join(", ", usbIds.Select(x => $"\"{x}\""))} ]" : "";
        File.WriteAllText(path, $"{{ \"format\": 2, \"name\": \"{name}\"{modelProperty}{modelsProperty}{usbIdsProperty} }}");
        if (lastWriteTime != null)
            File.SetLastWriteTimeUtc(path, lastWriteTime.Value);

        return path;
    }

    private static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    private static TestDevice CreateDevice(string manufacturer = "Test", RGBDeviceType type = RGBDeviceType.Keyboard, string model = "Test", string hardwareKey = "test", UsbId? usbId = null)
        => TestDevice.Create(new TestDeviceInfo { Manufacturer = manufacturer, DeviceType = type, Model = model, UsbId = usbId }, hardwareKey);

    #endregion

    #region FileSystemLayoutResolver

    [TestMethod]
    public void DefaultPatternTest()
    {
        WriteJsonLayout(Path.Combine("RGB.NET", "Keyboard", "Model 1.json"), "Found");
        FileSystemLayoutResolver resolver = new(_root);

        Assert.AreEqual(FileSystemLayoutResolver.DEFAULT_PATTERN, resolver.Pattern);
        Assert.AreEqual("Found", resolver.Resolve(CreateDevice("RGB.NET", RGBDeviceType.Keyboard, "Model 1"))?.Name);
        Assert.IsNull(resolver.Resolve(CreateDevice("RGB.NET", RGBDeviceType.Mouse, "Model 1")));
    }

    [TestMethod]
    public void CustomPatternTest()
    {
        WriteLayout(Path.Combine("Layouts", "Model 1-RGB.NET.xml"), "Found");
        FileSystemLayoutResolver resolver = new(_root, "Layouts/{Model}-{Manufacturer}.xml");

        Assert.AreEqual("Found", resolver.Resolve(CreateDevice("RGB.NET", model: "Model 1"))?.Name);
    }

    [TestMethod]
    public void JsonBeforeXmlTest()
    {
        WriteLayout(Path.Combine("Test", "Keyboard", "Test.xml"), "Xml");
        FileSystemLayoutResolver resolver = new(_root);

        Assert.AreEqual("Xml", resolver.Resolve(CreateDevice())?.Name);

        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Test.json"), "Json");
        Assert.AreEqual("Json", resolver.Resolve(CreateDevice())?.Name);

        // An extension in the pattern is used as it is
        Assert.AreEqual("Xml", new FileSystemLayoutResolver(_root, "{Manufacturer}/{DeviceType}/{Model}.xml").Resolve(CreateDevice())?.Name);
    }

    [TestMethod]
    public void ExtensionIsAddedToTheModelTest()
    {
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Model 1.5.json"), "Found");
        WriteJsonLayout("Test.Model 2.json", "Placeholder");

        Assert.AreEqual("Found", new FileSystemLayoutResolver(_root).Resolve(CreateDevice(model: "Model 1.5"))?.Name);

        // A placeholder after the dot is no extension
        Assert.AreEqual("Placeholder", new FileSystemLayoutResolver(_root, "{Manufacturer}.{Model}").Resolve(CreateDevice(model: "Model 2"))?.Name);
    }

    [TestMethod]
    public void InvalidJsonDoesNotFallBackTest()
    {
        string path = Path.Combine(_root, "Test", "Keyboard", "Test.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, "{ \"format\": 2, \"nmae\": \"Test\" }");
        WriteLayout(Path.Combine("Test", "Keyboard", "Test.xml"), "Xml");
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Other.json"), "Alias", "Test");

        TestLogger logger = new();
        Assert.IsNull(new FileSystemLayoutResolver(_root, loggerFactory: logger).Resolve(CreateDevice()));
        Assert.AreEqual(1, logger.Count(4000));
    }

    [TestMethod]
    public void ModelAliasTest()
    {
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Model 1.json"), "Found", "Model 1", ["Model 1 SE", "Model 1 Pro"]);
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Other.json"), "Other", "Model 2");
        WriteJsonLayout(Path.Combine("Test", "Mouse", "Mouse.json"), "Mouse", models: ["Model 3"]);
        FileSystemLayoutResolver resolver = new(_root);

        Assert.AreEqual("Found", resolver.Resolve(CreateDevice(model: "Model 1 Pro"))?.Name);
        Assert.AreEqual("Found", resolver.Resolve(CreateDevice(model: "model 1 se"))?.Name);

        // The model of the layout counts as well
        Assert.AreEqual("Other", resolver.Resolve(CreateDevice(model: "Model 2"))?.Name);

        // Only the directory of the device is searched
        Assert.IsNull(resolver.Resolve(CreateDevice(model: "Model 3")));
        Assert.AreEqual("Mouse", resolver.Resolve(CreateDevice(type: RGBDeviceType.Mouse, model: "Model 3"))?.Name);

        // Without the model in the pattern there is nothing to search for
        Assert.IsNull(new FileSystemLayoutResolver(_root, "{Manufacturer}/{DeviceType}/Missing").Resolve(CreateDevice(model: "Model 2")));
    }

    [TestMethod]
    public void ModelAliasOrderTest()
    {
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "B.json"), "B", models: ["Model 1"]);
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "A.json"), "A", models: ["Model 1"]);
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Model 1.json"), "Direct");
        FileSystemLayoutResolver resolver = new(_root);

        // The file of the model wins, then the first by name
        Assert.AreEqual("Direct", resolver.Resolve(CreateDevice(model: "Model 1"))?.Name);

        File.Delete(Path.Combine(_root, "Test", "Keyboard", "Model 1.json"));
        Assert.AreEqual("A", resolver.Resolve(CreateDevice(model: "Model 1"))?.Name);
    }

    [TestMethod]
    public void UsbIdBeforeModelFileBeforeAliasTest()
    {
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Model 1.json"), "Direct");
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Alias.json"), "Alias", models: ["Model 1"]);
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Variant B.json"), "Variant B", usbIds: ["1234:0002", "1234:0003"]);
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "Variant A.json"), "Variant A", usbIds: ["1234:0003"]);
        WriteJsonLayout(Path.Combine("Test", "Mouse", "Mouse.json"), "Mouse", usbIds: ["1234:0004"]);
        FileSystemLayoutResolver resolver = new(_root);

        // The USB id wins over the file of the model, the first by name wins
        Assert.AreEqual("Variant B", resolver.Resolve(CreateDevice(model: "Model 1", usbId: new UsbId(0x1234, 0x0002)))?.Name);
        Assert.AreEqual("Variant A", resolver.Resolve(CreateDevice(model: "Model 1", usbId: new UsbId(0x1234, 0x0003)))?.Name);

        // Another USB id, or none, gets the file of the model
        Assert.AreEqual("Direct", resolver.Resolve(CreateDevice(model: "Model 1", usbId: new UsbId(0x1234, 0x0001)))?.Name);
        Assert.AreEqual("Direct", resolver.Resolve(CreateDevice(model: "Model 1"))?.Name);

        // Only the directory of the device is searched
        Assert.AreEqual("Direct", resolver.Resolve(CreateDevice(model: "Model 1", usbId: new UsbId(0x1234, 0x0004)))?.Name);

        // The USB id wins over an alias too
        File.Delete(Path.Combine(_root, "Test", "Keyboard", "Model 1.json"));
        Assert.AreEqual("Alias", resolver.Resolve(CreateDevice(model: "Model 1", usbId: new UsbId(0x1234, 0x0001)))?.Name);
        Assert.AreEqual("Variant B", resolver.Resolve(CreateDevice(model: "Model 1", usbId: new UsbId(0x1234, 0x0002)))?.Name);

        // Without the model in the pattern the directory is searched for the USB id as well
        Assert.AreEqual("Variant A", new FileSystemLayoutResolver(_root, "{Manufacturer}/{DeviceType}/Missing").Resolve(CreateDevice(usbId: new UsbId(0x1234, 0x0003)))?.Name);
    }

    [TestMethod]
    public void BrokenTextDoesNotStopTheSearchTest()
    {
        // Saved as Latin-1, and a lone surrogate
        string directory = Path.Combine(_root, "Test", "Keyboard");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "A.json"), [.. "{ \"format\": 2, \"name\": \"F"u8, 0xFC, .. "r\" }"u8]);
        File.WriteAllText(Path.Combine(directory, "B.json"), """{ "format": 2, "name": "\uD800" }""");
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "C.json"), "Found", usbIds: ["1234:5678"]);

        TestLogger logger = new();
        FileSystemLayoutResolver resolver = new(_root, loggerFactory: logger);

        Assert.AreEqual("Found", resolver.Resolve(CreateDevice(model: "Model 1", usbId: new UsbId(0x1234, 0x5678)))?.Name);
        Assert.AreEqual(2, logger.Count(4000));
    }

    [TestMethod]
    public void ModelAliasCacheTest()
    {
        string path = WriteJsonLayout(Path.Combine("Test", "Keyboard", "Other.json"), "First", models: ["Model 1"], lastWriteTime: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        FileSystemLayoutResolver resolver = new(_root);

        DeviceLayout first = resolver.Resolve(CreateDevice(model: "Model 1"));
        Assert.AreEqual("First", first?.Name);
        Assert.AreSame(first, resolver.Resolve(CreateDevice(model: "Model 1")));

        // A changed file is loaded again, even if the directory did not change
        WriteJsonLayout(path, "Second", models: ["Model 2"], lastWriteTime: new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        Assert.IsNull(resolver.Resolve(CreateDevice(model: "Model 1")));
        Assert.AreEqual("Second", resolver.Resolve(CreateDevice(model: "Model 2"))?.Name);

        // So is a new one
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "New.json"), "New", models: ["Model 1"]);
        Assert.AreEqual("New", resolver.Resolve(CreateDevice(model: "Model 1"))?.Name);
    }

    [TestMethod]
    public void LegacyNoticeTest()
    {
        string path = WriteLayout(Path.Combine("Test", "Keyboard", "Test.xml"), "First", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        WriteJsonLayout(Path.Combine("Test", "Mouse", "Test.json"), "Json");

        TestLogger logger = new();
        FileSystemLayoutResolver resolver = new(_root, loggerFactory: logger);

        Assert.AreEqual("First", resolver.Resolve(CreateDevice())?.Name);
        Assert.AreEqual("Json", resolver.Resolve(CreateDevice(type: RGBDeviceType.Mouse))?.Name);

        Assert.AreEqual(1, logger.Count(4001));
        Assert.IsTrue(logger.Entries.TryPeek(out (int EventId, LogLevel Level, string Message, Exception Exception) entry));
        Assert.AreEqual(LogLevel.Information, entry.Level);
        Assert.Contains(path, entry.Message);
        Assert.Contains("rgbnet-layout convert", entry.Message);

        // Once per file, not per change
        WriteLayout(path, "Second", new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        Assert.AreEqual("Second", resolver.Resolve(CreateDevice())?.Name);
        Assert.AreEqual(1, logger.Count(4001));
    }

    [TestMethod]
    public void InvalidFileNameCharsTest()
    {
        WriteLayout(Path.Combine("--", "Keyboard", "A-B-C-D-E.xml"), "Found");
        FileSystemLayoutResolver resolver = new(_root);

        // ".." would point to the parent directory
        Assert.AreEqual("Found", resolver.Resolve(CreateDevice("..", RGBDeviceType.Keyboard, "A/B:C*D\\E"))?.Name);
    }

    [TestMethod]
    public void EmptyValueTest()
    {
        WriteLayout(Path.Combine("Test", "Keyboard", ".xml"), "Found");
        WriteLayout("Test.xml", "Found");

        Assert.IsNull(new FileSystemLayoutResolver(_root).Resolve(CreateDevice(model: "")));
        Assert.IsNull(new FileSystemLayoutResolver(_root).Resolve(CreateDevice(model: " ")));

        // Values that are not used by the pattern can be empty
        Assert.AreEqual("Found", new FileSystemLayoutResolver(_root, "{Manufacturer}.xml").Resolve(CreateDevice(model: ""))?.Name);
    }

    [TestMethod]
    public void MissingFileTest()
    {
        FileSystemLayoutResolver resolver = new(_root);
        TestDevice device = CreateDevice();

        Assert.IsNull(resolver.Resolve(device));

        // Missing files are not cached
        WriteLayout(Path.Combine("Test", "Keyboard", "Test.xml"), "Found");
        Assert.AreEqual("Found", resolver.Resolve(device)?.Name);
    }

    [TestMethod]
    public void CacheTest()
    {
        string path = WriteLayout(Path.Combine("Test", "Keyboard", "Test.xml"), "First", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        FileSystemLayoutResolver resolver = new(_root);
        TestDevice device = CreateDevice();

        DeviceLayout first = resolver.Resolve(device);
        Assert.AreSame(first, resolver.Resolve(device));
        Assert.AreSame(first, resolver.Resolve(CreateDevice(hardwareKey: "other")));

        WriteLayout(path, "Second", new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        Assert.AreEqual("Second", resolver.Resolve(device)?.Name);
    }

    [TestMethod]
    public void InvalidFileTest()
    {
        string path = Path.Combine(_root, "Test", "Keyboard", "Test.xml");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, "<Device><Width>wide</Width></Device>");
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        TestLogger logger = new();
        FileSystemLayoutResolver resolver = new(_root, loggerFactory: logger);
        TestDevice device = CreateDevice();

        Assert.IsNull(resolver.Resolve(device));
        Assert.IsNull(resolver.Resolve(device));

        // Logged once per change of the file
        Assert.AreEqual(1, logger.Count(4000));
        Assert.IsTrue(logger.Entries.TryPeek(out (int EventId, LogLevel Level, string Message, Exception Exception) entry));
        Assert.AreEqual(LogLevel.Warning, entry.Level);
        Assert.Contains($"{path}(1,10)", entry.Message);

        WriteLayout(path, "Fixed", new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        Assert.AreEqual("Fixed", resolver.Resolve(device)?.Name);
    }

    [TestMethod]
    public void LockedFileTest()
    {
        string path = WriteJsonLayout(Path.Combine("Test", "Keyboard", "Test.json"), "Found");

        TestLogger logger = new();
        FileSystemLayoutResolver resolver = new(_root, loggerFactory: logger);
        TestDevice device = CreateDevice();

        using (Lock(path))
        {
            Assert.IsNull(resolver.Resolve(device));
            Assert.IsNull(resolver.Resolve(device));
            Assert.AreEqual(1, logger.Count(4000));
        }

        // The file did not change, but it was never read
        DeviceLayout layout = resolver.Resolve(device);
        Assert.AreEqual("Found", layout?.Name);

        // A loaded layout is cached, so a lock does not matter until the file changes
        using (Lock(path))
            Assert.AreSame(layout, resolver.Resolve(device));

        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        // It worked in between, so it is logged again
        using (Lock(path))
            Assert.IsNull(resolver.Resolve(device));

        Assert.AreEqual(2, logger.Count(4000));
        Assert.AreEqual("Found", resolver.Resolve(device)?.Name);
    }

    [TestMethod]
    public void LockedFileDoesNotStopTheSearchTest()
    {
        string locked = WriteJsonLayout(Path.Combine("Test", "Keyboard", "A.json"), "A", models: ["Test"]);
        WriteJsonLayout(Path.Combine("Test", "Keyboard", "B.json"), "B", models: ["Test"]);

        FileSystemLayoutResolver resolver = new(_root);
        using (Lock(locked))
            Assert.AreEqual("B", resolver.Resolve(CreateDevice())?.Name);

        Assert.AreEqual("A", resolver.Resolve(CreateDevice())?.Name);
    }

    [TestMethod]
    public void FileSystemArgumentsTest()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new FileSystemLayoutResolver(null));
        Assert.ThrowsExactly<ArgumentException>(() => new FileSystemLayoutResolver(" "));
        Assert.ThrowsExactly<ArgumentException>(() => new FileSystemLayoutResolver(_root, ""));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FileSystemLayoutResolver(_root).Resolve(null));

        Assert.AreEqual(Path.GetFullPath(_root), new FileSystemLayoutResolver(_root).Root);
    }

    #endregion

    #region DeviceIdLayoutResolver

    [TestMethod]
    public void DeviceIdTest()
    {
        DeviceIdLayoutResolver resolver = new();
        TestDevice device = CreateDevice(hardwareKey: "1");
        DeviceLayout first = new() { Name = "First" };
        DeviceLayout second = new() { Name = "Second" };

        Assert.IsNull(resolver.Resolve(device));

        resolver.Set(device.Id, first);
        Assert.AreSame(first, resolver.Resolve(device));
        Assert.IsNull(resolver.Resolve(CreateDevice(hardwareKey: "2")));

        // A new device with the same id gets the same layout
        Assert.AreSame(first, resolver.Resolve(CreateDevice(hardwareKey: "1")));

        resolver.Set(device.Id, second);
        Assert.AreSame(second, resolver.Resolve(device));

        Assert.IsTrue(resolver.Remove(device.Id));
        Assert.IsFalse(resolver.Remove(device.Id));
        Assert.IsNull(resolver.Resolve(device));
    }

    [TestMethod]
    public void DeviceIdArgumentsTest()
    {
        DeviceIdLayoutResolver resolver = new();

        Assert.ThrowsExactly<ArgumentException>(() => resolver.Set(default, new DeviceLayout()));
        Assert.ThrowsExactly<ArgumentNullException>(() => resolver.Set(new DeviceId("Test", "1"), null));
        Assert.ThrowsExactly<ArgumentNullException>(() => resolver.Resolve(null));
    }

    #endregion

    #region CompositeLayoutResolver

    [TestMethod]
    public void CompositeTest()
    {
        DeviceIdLayoutResolver user = new();
        DeviceIdLayoutResolver defaults = new();
        CompositeLayoutResolver resolver = new(user, defaults);

        TestDevice device = CreateDevice(hardwareKey: "1");
        DeviceLayout userLayout = new() { Name = "User" };
        DeviceLayout defaultLayout = new() { Name = "Default" };

        Assert.IsNull(resolver.Resolve(device));

        defaults.Set(device.Id, defaultLayout);
        Assert.AreSame(defaultLayout, resolver.Resolve(device));

        // The first resolver with a layout wins
        user.Set(device.Id, userLayout);
        Assert.AreSame(userLayout, resolver.Resolve(device));
    }

    [TestMethod]
    public void CompositeCopiesResolversTest()
    {
        DeviceIdLayoutResolver first = new();
        ILayoutResolver[] resolvers = [first];
        CompositeLayoutResolver resolver = new(resolvers);

        resolvers[0] = new DeviceIdLayoutResolver();

        Assert.HasCount(1, resolver.Resolvers);
        Assert.AreSame(first, resolver.Resolvers[0]);
    }

    [TestMethod]
    public void CompositeArgumentsTest()
    {
        Assert.IsNull(new CompositeLayoutResolver().Resolve(CreateDevice()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CompositeLayoutResolver(null));
        Assert.ThrowsExactly<ArgumentException>(() => new CompositeLayoutResolver(new DeviceIdLayoutResolver(), null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CompositeLayoutResolver().Resolve(null));
    }

    #endregion
}
