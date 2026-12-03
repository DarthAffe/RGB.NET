// ReSharper disable MemberCanBePrivate.Global

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc cref="AbstractBindable" />
/// <inheritdoc cref="IDecoratable{T}" />
public abstract class Decoratable<T> : AbstractBindable, IDecoratable<T>
    where T : IDecorator
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private ImmutableArray<T> _decorators = [];

    /// <inheritdoc />
    /// <remarks>
    /// It is sorted by <see cref="IDecorator.Order"/>. If an order changed it is re-sorted the next time it is read.
    /// </remarks>
    public ImmutableArray<T> Decorators
    {
        get
        {
            ImmutableArray<T> decorators = _decorators;
            if (IsSorted(decorators.AsSpan())) return decorators;

            lock (_lock)
                return _decorators = Sort(_decorators);
        }
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public void AddDecorator(T decorator)
    {
        ArgumentNullException.ThrowIfNull(decorator);

        lock (_lock)
        {
            if (_decorators.Contains(decorator)) return;
            _decorators = Sort(_decorators.Add(decorator));
        }

        decorator.OnAttached(this);
    }

    /// <inheritdoc />
    public bool RemoveDecorator(T decorator)
    {
        lock (_lock)
        {
            int index = _decorators.IndexOf(decorator);
            if (index < 0) return false;

            _decorators = _decorators.RemoveAt(index);
        }

        decorator.OnDetached(this);
        return true;
    }

    /// <inheritdoc />
    bool IDecoratable.RemoveDecorator(IDecorator decorator) => (decorator is T typed) && RemoveDecorator(typed);

    /// <summary>
    /// Removes all decorators.
    /// </summary>
    public void RemoveAllDecorators()
    {
        ImmutableArray<T> decorators;
        lock (_lock)
        {
            decorators = _decorators;
            _decorators = [];
        }

        foreach (T decorator in decorators)
            decorator.OnDetached(this);
    }

    private static bool IsSorted(ReadOnlySpan<T> decorators)
    {
        for (int i = 1; i < decorators.Length; i++)
            if (decorators[i - 1].Order > decorators[i].Order)
                return false;

        return true;
    }

    // OrderBy is stable, so equal orders stay in the order they were added
    private static ImmutableArray<T> Sort(ImmutableArray<T> decorators)
        => IsSorted(decorators.AsSpan()) ? decorators : [.. decorators.OrderBy(x => x.Order)];

    #endregion
}
