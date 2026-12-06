using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;

namespace RGB.NET.Core;

/// <summary>
/// Represents the ordered list of <see cref="IColorCorrection"/> applied to a device.
/// </summary>
/// <remarks>
/// Changes replace an immutable snapshot, so the collection can be changed from any thread while it is applied or enumerated.
/// </remarks>
public sealed class ColorCorrectionCollection : IReadOnlyCollection<IColorCorrection>
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private ImmutableArray<IColorCorrection> _corrections = [];

    /// <inheritdoc />
    public int Count => _corrections.Length;

    #endregion

    #region Methods

    /// <summary>
    /// Adds the specified <see cref="IColorCorrection"/> to the end of the collection.
    /// </summary>
    /// <param name="correction">The correction to add.</param>
    public void Add(IColorCorrection correction)
    {
        ArgumentNullException.ThrowIfNull(correction);

        lock (_lock)
            _corrections = _corrections.Add(correction);
    }

    /// <summary>
    /// Removes the first occurrence of the specified <see cref="IColorCorrection"/>.
    /// </summary>
    /// <param name="correction">The correction to remove.</param>
    /// <returns><c>true</c> if the correction was removed; otherwise, <c>false</c>.</returns>
    public bool Remove(IColorCorrection correction)
    {
        lock (_lock)
        {
            ImmutableArray<IColorCorrection> corrections = _corrections.Remove(correction);
            if (corrections.Length == _corrections.Length) return false;

            _corrections = corrections;
            return true;
        }
    }

    /// <summary>
    /// Removes all corrections.
    /// </summary>
    public void Clear()
    {
        lock (_lock)
            _corrections = [];
    }

    /// <summary>
    /// Determines whether the collection contains the specified <see cref="IColorCorrection"/>.
    /// </summary>
    /// <param name="correction">The correction to locate.</param>
    /// <returns><c>true</c> if the correction is found; otherwise, <c>false</c>.</returns>
    public bool Contains(IColorCorrection correction) => _corrections.Contains(correction);

    /// <summary>
    /// Applies all corrections in order to the specified colors.
    /// </summary>
    /// <param name="context">The device and its LEDs, one per color.</param>
    /// <param name="colors">The colors to correct.</param>
    public void Apply(in ColorCorrectionContext context, Span<Color> colors)
    {
        foreach (IColorCorrection correction in _corrections)
            correction.Apply(in context, colors);
    }

    /// <summary>
    /// Returns an enumerator over the current snapshot.
    /// </summary>
    /// <returns>An enumerator that is not affected by later changes.</returns>
    public ImmutableArray<IColorCorrection>.Enumerator GetEnumerator() => _corrections.GetEnumerator();

    /// <inheritdoc />
    IEnumerator<IColorCorrection> IEnumerable<IColorCorrection>.GetEnumerator() => ((IEnumerable<IColorCorrection>)_corrections).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)_corrections).GetEnumerator();

    #endregion
}
