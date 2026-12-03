// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <inheritdoc />
/// <summary>
/// Represents a resolver asking other resolvers in order.
/// </summary>
/// <remarks>
/// The first layout found wins.
/// </remarks>
public sealed class CompositeLayoutResolver : ILayoutResolver
{
    #region Properties & Fields

    /// <summary>
    /// Gets the resolvers in the order they are asked.
    /// </summary>
    public ImmutableArray<ILayoutResolver> Resolvers { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CompositeLayoutResolver"/> class.
    /// </summary>
    /// <param name="resolvers">The resolvers in the order they are asked, for example user layouts before the default ones.</param>
    public CompositeLayoutResolver(params ILayoutResolver[] resolvers)
    {
        ArgumentNullException.ThrowIfNull(resolvers);
        if (Array.IndexOf(resolvers, null) >= 0) throw new ArgumentException("The resolvers cannot contain null.", nameof(resolvers));

        this.Resolvers = [.. resolvers];
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public DeviceLayout? Resolve(IRGBDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        foreach (ILayoutResolver resolver in Resolvers)
        {
            DeviceLayout? layout = resolver.Resolve(device);
            if (layout != null) return layout;
        }

        return null;
    }

    #endregion
}
