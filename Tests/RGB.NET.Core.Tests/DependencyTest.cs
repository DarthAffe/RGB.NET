using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests;

/// <summary>
/// Checks the dependency rules between the RGB.NET packages by reading the references of the built assemblies.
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
    private const string DEBUG = "RGB.NET.Devices.Debug";
    private const string PROVIDER_PREFIX = "RGB.NET.Devices.";

    // Core takes an ILoggerFactory everywhere, so every package may log
    private const string LOGGING = "Microsoft.Extensions.Logging.Abstractions";

    // the assemblies of Microsoft.Extensions.Hosting.Abstractions and Microsoft.Extensions.Options.ConfigurationExtensions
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

    // providers can use any vendor library, but of RGB.NET only these
    private static readonly string[] PROVIDER_REFERENCES = [CORE, HID];

    private static readonly string FRAMEWORK_DIRECTORY = Path.GetDirectoryName(typeof(object).Assembly.Location)!;

    #endregion

    #region Helper

    private static bool IsFramework(AssemblyName reference) => File.Exists(Path.Combine(FRAMEWORK_DIRECTORY, reference.Name + ".dll"));

    private static IEnumerable<string> GetReferences(string assemblyName)
        => Assembly.Load(assemblyName).GetReferencedAssemblies().Where(x => !IsFramework(x)).Select(x => x.Name!);

    // every RGB.NET assembly the test project references, without the test assemblies
    private static IEnumerable<string> GetRGBNETAssemblies()
        => Directory.GetFiles(AppContext.BaseDirectory, "RGB.NET.*.dll")
                    .Select(Path.GetFileNameWithoutExtension)
                    .Where(x => !x!.EndsWith(".Tests", StringComparison.Ordinal))
                    .Select(x => x!);

    private static IEnumerable<string> GetProviders() => GetRGBNETAssemblies().Where(x => x.StartsWith(PROVIDER_PREFIX, StringComparison.Ordinal));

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
    public void ProvidersReferenceOnlyCoreAndHID()
    {
        string[] providers = [.. GetProviders()];
        Assert.IsNotEmpty(providers, "No provider is referenced by the test project.");

        foreach (string provider in providers)
        {
            // the Debug provider builds its devices from layouts
            string[] allowed = provider == DEBUG ? [.. PROVIDER_REFERENCES, LAYOUT] : PROVIDER_REFERENCES;
            string[] forbidden = [.. GetReferences(provider).Where(x => x.StartsWith("RGB.NET.", StringComparison.Ordinal)).Except(allowed)];

            Assert.IsEmpty(forbidden, $"{provider} references {string.Join(", ", forbidden)}");
        }
    }

    [TestMethod]
    public void ProvidersReferenceCore()
    {
        foreach (string provider in GetProviders())
            Assert.Contains(CORE, GetReferences(provider), $"{provider} does not reference {CORE}");
    }

    [TestMethod]
    public void EveryAssemblyHasARule()
    {
        string[] unknown = [.. GetRGBNETAssemblies().Where(x => !PACKAGE_REFERENCES.ContainsKey(x) && !x.StartsWith(PROVIDER_PREFIX, StringComparison.Ordinal))];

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
