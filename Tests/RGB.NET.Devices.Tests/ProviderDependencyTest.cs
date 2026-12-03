using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// Checks the dependency rule of the providers by reading the references of the built assemblies. It is the provider part of the DependencyTest in RGB.NET.Core.Tests, which cannot reference vendor providers.
/// </summary>
[TestClass]
public class ProviderDependencyTest
{
    #region Constants

    private const string CORE = "RGB.NET.Core";
    private const string PROVIDER_PREFIX = "RGB.NET.Devices.";

    // providers can use any vendor library, but of RGB.NET only these
    private static readonly string[] PROVIDER_REFERENCES = [CORE, "RGB.NET.HID"];

    private static readonly string FRAMEWORK_DIRECTORY = Path.GetDirectoryName(typeof(object).Assembly.Location)!;

    #endregion

    #region Helper

    private static bool IsFramework(AssemblyName reference) => File.Exists(Path.Combine(FRAMEWORK_DIRECTORY, reference.Name + ".dll"));

    private static IEnumerable<string> GetReferences(string assemblyName)
        => Assembly.Load(assemblyName).GetReferencedAssemblies().Where(x => !IsFramework(x)).Select(x => x.Name!);

    // every provider the test project references, without the test assemblies
    private static IEnumerable<string> GetProviders()
        => Directory.GetFiles(AppContext.BaseDirectory, $"{PROVIDER_PREFIX}*.dll")
                    .Select(Path.GetFileNameWithoutExtension)
                    .Where(x => !x!.EndsWith(".Tests", StringComparison.Ordinal))
                    .Select(x => x!);

    #endregion

    #region Tests

    [TestMethod]
    public void ProvidersReferenceOnlyCoreAndHID()
    {
        string[] providers = [.. GetProviders()];
        Assert.IsNotEmpty(providers, "No provider is referenced by the test project.");

        foreach (string provider in providers)
        {
            string[] forbidden = [.. GetReferences(provider).Where(x => x.StartsWith("RGB.NET.", StringComparison.Ordinal)).Except(PROVIDER_REFERENCES)];

            Assert.IsEmpty(forbidden, $"{provider} references {string.Join(", ", forbidden)}");
        }
    }

    [TestMethod]
    public void ProvidersReferenceCore()
    {
        foreach (string provider in GetProviders())
            Assert.Contains(CORE, GetReferences(provider), $"{provider} does not reference {CORE}");
    }

    #endregion
}
