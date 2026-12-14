using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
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
    private const string LAYOUT = "RGB.NET.Layout";
    private const string DEBUG = "RGB.NET.Devices.Debug";
    private const string PROVIDER_PREFIX = "RGB.NET.Devices.";
    private const string SOLUTION = "RGB.NET.slnx";

    // Providers can use any vendor library, but of RGB.NET only these
    private static readonly string[] PROVIDER_REFERENCES = [CORE, "RGB.NET.HID"];

    private static readonly string FRAMEWORK_DIRECTORY = Path.GetDirectoryName(typeof(object).Assembly.Location)!;

    #endregion

    #region Helper

    private static bool IsFramework(AssemblyName reference) => File.Exists(Path.Combine(FRAMEWORK_DIRECTORY, reference.Name + ".dll"));

    private static IEnumerable<string> GetReferences(string assemblyName)
        => Assembly.Load(assemblyName).GetReferencedAssemblies().Where(x => !IsFramework(x)).Select(x => x.Name!);

    // Every provider the test project references, without the test assemblies
    private static IEnumerable<string> GetProviders()
        => Directory.GetFiles(AppContext.BaseDirectory, $"{PROVIDER_PREFIX}*.dll")
                    .Select(Path.GetFileNameWithoutExtension)
                    .Where(x => !x!.EndsWith(".Tests", StringComparison.Ordinal))
                    .Select(x => x!);

    // Every provider project of the solution, without the tests
    private static IEnumerable<string> GetSolutionProviders()
    {
        DirectoryInfo directory = new(AppContext.BaseDirectory);
        while ((directory != null) && !File.Exists(Path.Combine(directory.FullName, SOLUTION)))
            directory = directory.Parent;

        Assert.IsNotNull(directory, $"{SOLUTION} was not found above the test output.");

        return XDocument.Load(Path.Combine(directory.FullName, SOLUTION))
                        .Descendants("Project")
                        .Select(x => (string)x.Attribute("Path")!)
                        .Where(x => !x.StartsWith("Tests/", StringComparison.Ordinal))
                        .Select(Path.GetFileNameWithoutExtension)
                        .Where(x => x!.StartsWith(PROVIDER_PREFIX, StringComparison.Ordinal))
                        // RGB.NET.Devices.Corsair_Legacy builds RGB.NET.Devices.CorsairLegacy
                        .Select(x => x!.Replace("_", string.Empty, StringComparison.Ordinal));
    }

    #endregion

    #region Tests

    [TestMethod]
    public void EveryProviderOfTheSolutionIsChecked()
    {
        string[] missing = [.. GetSolutionProviders().Except(GetProviders())];

        Assert.IsEmpty(missing, $"The test project does not reference {string.Join(", ", missing)}");
    }

    [TestMethod]
    public void ProvidersReferenceOnlyCoreAndHID()
    {
        string[] providers = [.. GetProviders()];
        Assert.IsNotEmpty(providers, "No provider is referenced by the test project.");

        foreach (string provider in providers)
        {
            // The Debug provider builds its devices from layouts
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

    #endregion
}
