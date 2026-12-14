using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests;

/// <summary>
/// Checks the dependency rules between the RGB.NET packages by reading the references of the built assemblies. The rules of the providers are checked by the ProviderDependencyTest in RGB.NET.Devices.Tests.
/// </summary>
[TestClass]
public class DependencyTest
{
    #region Constants

    private const string CORE = "RGB.NET.Core";
    private const string RENDERING = "RGB.NET.Rendering";
    private const string LAYOUT = "RGB.NET.Layout";
    private const string HID = "RGB.NET.HID";
    private const string HOSTING = "RGB.NET.Hosting";

    // Core takes an ILoggerFactory everywhere, every package may log
    private const string LOGGING = "Microsoft.Extensions.Logging.Abstractions";

    // The assemblies of Microsoft.Extensions.Hosting.Abstractions and Microsoft.Extensions.Options.ConfigurationExtensions
    private static readonly string[] HOSTING_EXTENSIONS =
    [
        "Microsoft.Extensions.Hosting.Abstractions",
        "Microsoft.Extensions.DependencyInjection.Abstractions",
        "Microsoft.Extensions.Configuration.Abstractions",
        "Microsoft.Extensions.Configuration.Binder",
        "Microsoft.Extensions.Options"
    ];

    private static readonly Dictionary<string, string[]> PACKAGE_REFERENCES = new()
    {
        [CORE] = [LOGGING, "HPPH"],
        [RENDERING] = [CORE, LOGGING, "HPPH"],
        [LAYOUT] = [CORE, LOGGING],
        [HID] = [CORE, LOGGING, "HidSharp"],
        [HOSTING] = [CORE, LOGGING, .. HOSTING_EXTENSIONS],
    };

    private static readonly string FRAMEWORK_DIRECTORY = Path.GetDirectoryName(typeof(object).Assembly.Location)!;

    #endregion

    #region Helper

    private static bool IsFramework(AssemblyName reference) => File.Exists(Path.Combine(FRAMEWORK_DIRECTORY, reference.Name + ".dll"));

    private static IEnumerable<string> GetReferences(string assemblyName)
        => Assembly.Load(assemblyName).GetReferencedAssemblies().Where(x => !IsFramework(x)).Select(x => x.Name!);

    // Every RGB.NET assembly the test project references, without the test assemblies
    private static IEnumerable<string> GetRGBNETAssemblies()
        => Directory.GetFiles(AppContext.BaseDirectory, "RGB.NET.*.dll")
                    .Select(Path.GetFileNameWithoutExtension)
                    .Where(x => !x!.EndsWith(".Tests", StringComparison.Ordinal))
                    .Select(x => x!);

    #endregion

    #region Tests

    [TestMethod]
    [DataRow(CORE)]
    [DataRow(RENDERING)]
    [DataRow(LAYOUT)]
    [DataRow(HID)]
    [DataRow(HOSTING)]
    public void PackageReferencesOnlyAllowedAssemblies(string package)
    {
        string[] forbidden = [.. GetReferences(package).Except(PACKAGE_REFERENCES[package])];

        Assert.IsEmpty(forbidden, $"{package} references {string.Join(", ", forbidden)}");
    }

    [TestMethod]
    public void EveryAssemblyHasARule()
    {
        string[] unknown = [.. GetRGBNETAssemblies().Where(x => !PACKAGE_REFERENCES.ContainsKey(x))];

        Assert.IsEmpty(unknown, $"There is no dependency rule for {string.Join(", ", unknown)}");
    }

    [TestMethod]
    public void EveryPackageIsChecked()
    {
        string[] missing = [.. PACKAGE_REFERENCES.Keys.Except(GetRGBNETAssemblies())];

        Assert.IsEmpty(missing, $"The test project does not reference {string.Join(", ", missing)}");
    }

    #endregion
}
