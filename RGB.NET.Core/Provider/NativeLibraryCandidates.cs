using System;
using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the default paths of a native library, per operating system and architecture.
/// </summary>
/// <remarks>
/// Paths can be absolute or relative to <see cref="AppContext.BaseDirectory"/> and can contain environment variables like "%SystemRoot%".
/// </remarks>
public sealed class NativeLibraryCandidates
{
    #region Properties & Fields

    private readonly ImmutableArray<Candidate> _candidates;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NativeLibraryCandidates"/> class.
    /// </summary>
    /// <param name="paths">The paths used on every operating system and architecture.</param>
    public NativeLibraryCandidates(params ReadOnlySpan<string> paths)
        : this([], null, null, paths)
    { }

    private NativeLibraryCandidates(ImmutableArray<Candidate> candidates, OSPlatform? platform, Architecture? architecture, ReadOnlySpan<string> paths)
    {
        ImmutableArray<Candidate>.Builder builder = ImmutableArray.CreateBuilder<Candidate>(candidates.Length + paths.Length);
        builder.AddRange(candidates);
        foreach (string path in paths)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path, nameof(paths));
            builder.Add(new Candidate(platform, architecture, path));
        }

        this._candidates = builder.MoveToImmutable();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates new candidates containing these and the specified paths for one operating system.
    /// </summary>
    /// <param name="platform">The operating system the paths are used on.</param>
    /// <param name="paths">The paths to add.</param>
    /// <returns>The new candidates.</returns>
    public NativeLibraryCandidates With(OSPlatform platform, params ReadOnlySpan<string> paths) => new(_candidates, platform, null, paths);

    /// <summary>
    /// Creates new candidates containing these and the specified paths for one operating system and process architecture.
    /// </summary>
    /// <param name="platform">The operating system the paths are used on.</param>
    /// <param name="architecture">The process architecture the paths are used for.</param>
    /// <param name="paths">The paths to add.</param>
    /// <returns>The new candidates.</returns>
    public NativeLibraryCandidates With(OSPlatform platform, Architecture architecture, params ReadOnlySpan<string> paths) => new(_candidates, platform, architecture, paths);

    /// <summary>
    /// Gets the paths for the current operating system and process architecture, in the order they were added.
    /// </summary>
    /// <returns>The paths.</returns>
    public ImmutableArray<string> GetPaths() => GetPaths(RuntimeInformation.IsOSPlatform, RuntimeInformation.ProcessArchitecture);

    internal ImmutableArray<string> GetPaths(Func<OSPlatform, bool> isPlatform, Architecture architecture)
    {
        ImmutableArray<string>.Builder paths = ImmutableArray.CreateBuilder<string>();
        foreach (Candidate candidate in _candidates)
            if (((candidate.Platform == null) || isPlatform(candidate.Platform.Value))
             && ((candidate.Architecture == null) || (candidate.Architecture == architecture)))
                paths.Add(candidate.Path);

        return paths.DrainToImmutable();
    }

    #endregion

    #region Types

    private readonly record struct Candidate(OSPlatform? Platform, Architecture? Architecture, string Path);

    #endregion
}
