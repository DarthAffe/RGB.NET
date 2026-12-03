using System.Collections.Immutable;

namespace RGB.NET.Rendering;

/// <summary>
/// Represents a basic decoratable.
/// </summary>
public interface IDecoratable
{
    /// <summary>
    /// Removes the specified decorator.
    /// </summary>
    /// <param name="decorator">The decorator to remove.</param>
    /// <returns><c>true</c> if the decorator was removed; otherwise, <c>false</c>.</returns>
    bool RemoveDecorator(IDecorator decorator);
}

/// <inheritdoc />
/// <summary>
/// Represents a basic decoratable for a specific type of <see cref="IDecorator"/>.
/// </summary>
/// <typeparam name="T">The type of decorators this decoratable can be decorated with.</typeparam>
public interface IDecoratable<T> : IDecoratable
    where T : IDecorator
{
    /// <summary>
    /// Gets the decorators in the order they are applied.
    /// </summary>
    /// <remarks>
    /// It is a snapshot that is replaced on every change, so it can be used from any thread without locking.
    /// </remarks>
    ImmutableArray<T> Decorators { get; }

    /// <summary>
    /// Adds the specified decorator.
    /// </summary>
    /// <remarks>
    /// Adding a decorator that is already added does nothing.
    /// </remarks>
    /// <param name="decorator">The decorator to add.</param>
    void AddDecorator(T decorator);

    /// <summary>
    /// Removes the specified decorator.
    /// </summary>
    /// <param name="decorator">The decorator to remove.</param>
    /// <returns><c>true</c> if the decorator was removed; otherwise, <c>false</c>.</returns>
    bool RemoveDecorator(T decorator);
}
