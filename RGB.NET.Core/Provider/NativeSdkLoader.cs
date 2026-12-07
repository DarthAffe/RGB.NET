using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Loads the native library of a vendor SDK without changing the DLL search path of the process.
/// </summary>
public static class NativeSdkLoader
{
    #region Constants

    private const DllImportSearchPath SEARCH_PATH = DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.SafeDirectories;

    #endregion

    #region Methods

    /// <summary>
    /// Loads the first of the probed files that exists and can be loaded.
    /// </summary>
    /// <remarks>
    /// The search paths are probed first, then the paths of the candidates for the current operating system and process architecture.
    /// </remarks>
    /// <param name="candidates">The default paths of the library.</param>
    /// <param name="searchPaths">
    /// Additional paths probed before the candidates. Each one is either the path of the library or a directory.
    /// A directory is probed with the relative paths of the candidates first, like "x64/CUESDK.dll", and with their file names after that.
    /// Relative paths are relative to <see cref="AppContext.BaseDirectory"/>, environment variables are expanded.
    /// </param>
    /// <returns>The loaded library.</returns>
    /// <exception cref="DllNotFoundException">None of the probed files exists or can be loaded.</exception>
    public static NativeLibraryHandle Load(NativeLibraryCandidates candidates, IEnumerable<string>? searchPaths = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        ImmutableArray<string> probePaths = GetProbePaths(candidates.GetPaths(), searchPaths);

        StringBuilder probed = new();
        Exception? lastError = null;
        foreach (string path in probePaths)
        {
            if (!File.Exists(path))
            {
                probed.AppendLine().Append("  ").Append(path).Append(" (not found)");
                continue;
            }

            try
            {
                return new NativeLibraryHandle(NativeLibrary.Load(path, typeof(NativeSdkLoader).Assembly, SEARCH_PATH), path);
            }
            catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException)
            {
                lastError = ex;
                probed.AppendLine().Append("  ").Append(path).Append(" (").Append(ex.Message).Append(')');
            }
        }

        string message = probePaths.IsEmpty
                             ? $"There is no native library for {RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})."
                             : $"Failed to load the native library from any of the probed paths:{probed}";
        throw new DllNotFoundException(message, lastError);
    }

    internal static ImmutableArray<string> GetProbePaths(ImmutableArray<string> candidatePaths, IEnumerable<string>? searchPaths)
    {
        ImmutableArray<string>.Builder paths = ImmutableArray.CreateBuilder<string>();
        HashSet<string> added = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        void Add(string path)
        {
            if (added.Add(path))
                paths.Add(path);
        }

        if (searchPaths != null)
            foreach (string searchPath in searchPaths)
            {
                if (string.IsNullOrWhiteSpace(searchPath)) continue;

                string fullPath = GetFullPath(searchPath);
                if (File.Exists(fullPath))
                {
                    Add(fullPath);
                    continue;
                }

                // A copy of the SDK folder keeps its sub folders like x64/, a folder with just the library does not
                foreach (string candidate in candidatePaths)
                {
                    string expanded = Environment.ExpandEnvironmentVariables(candidate);
                    if (!Path.IsPathRooted(expanded))
                        Add(Path.GetFullPath(expanded, fullPath));
                }

                foreach (string candidate in candidatePaths)
                    Add(Path.Combine(fullPath, Path.GetFileName(Environment.ExpandEnvironmentVariables(candidate))));
            }

        foreach (string candidate in candidatePaths)
            Add(GetFullPath(candidate));

        return paths.DrainToImmutable();
    }

    private static string GetFullPath(string path) => Path.GetFullPath(Environment.ExpandEnvironmentVariables(path), AppContext.BaseDirectory);

    #endregion
}
