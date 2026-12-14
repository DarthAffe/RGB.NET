// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Collections.Immutable;
using System.Linq;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Represents the result of <see cref="LayoutChecker"/>.
/// </summary>
/// <param name="Layout">The loaded layout or <c>null</c> if it cannot be loaded.</param>
/// <param name="Problems">The problems found, in the order of the file as far as possible.</param>
public sealed record LayoutCheckResult(DeviceLayout? Layout, ImmutableArray<LayoutProblem> Problems)
{
    #region Properties & Fields

    /// <summary>
    /// Gets a value indicating whether there is a problem with the <see cref="LayoutProblemSeverity.Error"/> severity.
    /// </summary>
    public bool HasErrors => Problems.Any(x => x.Severity == LayoutProblemSeverity.Error);

    #endregion
}
