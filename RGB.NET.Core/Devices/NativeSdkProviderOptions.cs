using System.Collections.Generic;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents the options of providers using the native library of a vendor SDK.
/// </summary>
public class NativeSdkProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the paths probed for the native library before the default locations of the provider.
    /// </summary>
    /// <remarks>
    /// Each one is either the path of the library or a directory containing it, directly or in the sub folder of the default location like "x64".
    /// Relative paths are relative to the application directory.
    /// </remarks>
    /// <seealso cref="NativeSdkLoader.Load"/>
    public IList<string> LibrarySearchPaths { get; set; } = [];

    #endregion

    #region Methods

    /// <inheritdoc />
    protected internal override RGBDeviceProviderOptions Clone()
    {
        NativeSdkProviderOptions clone = (NativeSdkProviderOptions)base.Clone();
        clone.LibrarySearchPaths = LibrarySearchPaths == null ? null! : [.. LibrarySearchPaths];
        return clone;
    }

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if (LibrarySearchPaths == null) problems.Add(new OptionsProblem(null, nameof(LibrarySearchPaths), $"{nameof(LibrarySearchPaths)} cannot be null."));
    }

    #endregion
}
