using System;
using System.Collections;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace RGB.NET.Core;

/// <summary>
/// Represents a bidirectional mapping from <see cref="LedId"/> to a custom identifier.
/// </summary>
/// <remarks>
/// After <see cref="Freeze"/> the mapping cannot be changed anymore and is safe to share between devices and threads.
/// Enumerating the mapping, <see cref="LedIds"/> and <see cref="Mappings"/> keep the order the entries were added in, also after freezing.
/// </remarks>
/// <typeparam name="T">The identifier the <see cref="LedId"/> is mapped to.</typeparam>
public sealed class LedMapping<T> : IEnumerable<(LedId ledId, T mapping)>
    where T : notnull
{
    #region Properties & Fields

    /// <summary>
    /// Gets a frozen mapping without entries.
    /// </summary>
#pragma warning disable CA1000 // Like ImmutableArray<T>.Empty
    public static LedMapping<T> Empty { get; } = new LedMapping<T>().Freeze();
#pragma warning restore CA1000

    private OrderedDictionary<LedId, T>? _mapping = [];
    private Dictionary<T, LedId>? _reverseMapping = [];

    private FrozenDictionary<LedId, T>? _frozenMapping;
    private FrozenDictionary<T, LedId>? _frozenReverseMapping;

    // The frozen dictionaries don't keep the order
    private (LedId ledId, T mapping)[] _frozenEntries = [];
    private IReadOnlyCollection<LedId>? _frozenLedIds;
    private IReadOnlyCollection<T>? _frozenMappings;

    /// <summary>
    /// Gets a bool indicating whether this mapping is frozen and cannot be changed anymore.
    /// </summary>
    [MemberNotNullWhen(true, nameof(_frozenMapping), nameof(_frozenReverseMapping), nameof(_frozenLedIds), nameof(_frozenMappings))]
    [MemberNotNullWhen(false, nameof(_mapping), nameof(_reverseMapping))]
    public bool IsFrozen => _frozenMapping != null;

    /// <summary>
    /// Gets the number of entries in this mapping.
    /// </summary>
    public int Count => IsFrozen ? _frozenMapping.Count : _mapping.Count;

    /// <summary>
    /// Gets a collection of all mapped led ids.
    /// </summary>
    public IReadOnlyCollection<LedId> LedIds => IsFrozen ? _frozenLedIds : _mapping.Keys;

    /// <summary>
    /// Gets a collection of all mapped custom identifiers.
    /// </summary>
    public IReadOnlyCollection<T> Mappings => IsFrozen ? _frozenMappings : _mapping.Values;

    #endregion

    #region Indexer

    /// <summary>
    /// Gets or sets the custom identifier mapped to the specified <see cref="LedId"/>.
    /// </summary>
    /// <remarks>
    /// Setting replaces the previous entries of both the led id and the custom identifier.
    /// A led id that is already mapped keeps its position, a new one is added at the end.
    /// </remarks>
    /// <param name="ledId">The led id to get the mapped identifier.</param>
    /// <returns>The mapped identifier.</returns>
    public T this[LedId ledId]
    {
        get => IsFrozen ? _frozenMapping[ledId] : _mapping[ledId];
        set
        {
            ThrowIfFrozen();

            if (_mapping.TryGetValue(ledId, out T? oldMapping))
                _reverseMapping.Remove(oldMapping);
            if (_reverseMapping.Remove(value, out LedId oldLedId))
                _mapping.Remove(oldLedId);

            // Replacing the value keeps the position in the ordered dictionary
            _mapping[ledId] = value;
            _reverseMapping.Add(value, ledId);
        }
    }

    /// <summary>
    /// Gets or sets the <see cref="LedId"/> mapped to the specified custom identifier.
    /// </summary>
    /// <remarks>
    /// Setting replaces the previous entries of both the led id and the custom identifier.
    /// A led id that is already mapped keeps its position, a new one is added at the end.
    /// </remarks>
    /// <param name="mapping">The custom identifier to get the mapped led id.</param>
    /// <returns>The led id.</returns>
    public LedId this[T mapping]
    {
        get => IsFrozen ? _frozenReverseMapping[mapping] : _reverseMapping[mapping];
        set => this[value] = mapping;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds a new entry to the mapping.
    /// </summary>
    /// <param name="ledId">The <see cref="LedId"/> to map.</param>
    /// <param name="mapping">The custom identifier to map.</param>
    /// <exception cref="ArgumentException">Thrown if the led id or the custom identifier is already mapped.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the mapping is frozen.</exception>
    public void Add(LedId ledId, T mapping)
    {
        ThrowIfFrozen();
        if (_mapping.ContainsKey(ledId)) throw new ArgumentException($"The led id '{ledId}' is already mapped.", nameof(ledId));
        if (_reverseMapping.ContainsKey(mapping)) throw new ArgumentException($"The identifier '{mapping}' is already mapped.", nameof(mapping));

        _mapping.Add(ledId, mapping);
        _reverseMapping.Add(mapping, ledId);
    }

    /// <summary>
    /// Checks whether the specified <see cref="LedId"/> is mapped.
    /// </summary>
    /// <param name="ledId">The led id to check.</param>
    /// <returns><c>true</c> if the led id is mapped; otherwise <c>false</c>.</returns>
    public bool Contains(LedId ledId) => IsFrozen ? _frozenMapping.ContainsKey(ledId) : _mapping.ContainsKey(ledId);

    /// <summary>
    /// Checks whether the specified custom identifier is mapped.
    /// </summary>
    /// <param name="mapping">The custom identifier to check.</param>
    /// <returns><c>true</c> if the custom identifier is mapped; otherwise <c>false</c>.</returns>
    public bool Contains(T mapping) => IsFrozen ? _frozenReverseMapping.ContainsKey(mapping) : _reverseMapping.ContainsKey(mapping);

    /// <summary>
    /// Gets the custom identifier mapped to the specified led id.
    /// </summary>
    /// <param name="ledId">The led id to get the custom identifier for.</param>
    /// <param name="mapping">Contains the mapped custom identifier if there is a mapping for the specified led id.</param>
    /// <returns><c>true</c> if there was a custom identifier for the specified led id; otherwise <c>false</c>.</returns>
    public bool TryGetValue(LedId ledId, [MaybeNullWhen(false)] out T mapping)
        => IsFrozen ? _frozenMapping.TryGetValue(ledId, out mapping) : _mapping.TryGetValue(ledId, out mapping);

    /// <summary>
    /// Gets the led id mapped to the specified custom identifier.
    /// </summary>
    /// <param name="mapping">The custom identifier to get the led id for.</param>
    /// <param name="ledId">Contains the mapped led id if there is a mapping for the specified custom identifier.</param>
    /// <returns><c>true</c> if there was a led id for the specified custom identifier; otherwise <c>false</c>.</returns>
    public bool TryGetValue(T mapping, out LedId ledId)
        => IsFrozen ? _frozenReverseMapping.TryGetValue(mapping, out ledId) : _reverseMapping.TryGetValue(mapping, out ledId);

    /// <summary>
    /// Removes the specified led id and the mapped custom identifier.
    /// </summary>
    /// <param name="ledId">The led id to remove.</param>
    /// <returns><c>true</c> if there was a mapping for the led id to remove; otherwise <c>false</c>.</returns>
    /// <exception cref="InvalidOperationException">Thrown if the mapping is frozen.</exception>
    public bool Remove(LedId ledId)
    {
        ThrowIfFrozen();
        if (!_mapping.Remove(ledId, out T? mapping)) return false;

        _reverseMapping.Remove(mapping);
        return true;
    }

    /// <summary>
    /// Removes the specified custom identifier and the mapped led id.
    /// </summary>
    /// <param name="mapping">The custom identifier to remove.</param>
    /// <returns><c>true</c> if there was a mapping for the custom identifier to remove; otherwise <c>false</c>.</returns>
    /// <exception cref="InvalidOperationException">Thrown if the mapping is frozen.</exception>
    public bool Remove(T mapping)
    {
        ThrowIfFrozen();
        if (!_reverseMapping.Remove(mapping, out LedId ledId)) return false;

        _mapping.Remove(ledId);
        return true;
    }

    /// <summary>
    /// Removes all registered mappings.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if the mapping is frozen.</exception>
    public void Clear()
    {
        ThrowIfFrozen();

        _mapping.Clear();
        _reverseMapping.Clear();
    }

    /// <summary>
    /// Freezes this mapping.
    /// </summary>
    /// <remarks>
    /// Every change afterwards throws an <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <returns>This mapping.</returns>
    public LedMapping<T> Freeze()
    {
        if (IsFrozen) return this;

        _frozenEntries = new (LedId, T)[_mapping.Count];
        int i = 0;
        foreach ((LedId ledId, T mapping) in _mapping)
            _frozenEntries[i++] = (ledId, mapping);

        _frozenLedIds = [.. _mapping.Keys];
        _frozenMappings = [.. _mapping.Values];
        _frozenReverseMapping = _reverseMapping.ToFrozenDictionary();
        _frozenMapping = _mapping.ToFrozenDictionary();
        _mapping = null;
        _reverseMapping = null;

        return this;
    }

    [MemberNotNull(nameof(_mapping), nameof(_reverseMapping))]
    private void ThrowIfFrozen()
    {
        if (IsFrozen) throw new InvalidOperationException("The mapping is frozen and cannot be changed.");
    }

    /// <inheritdoc />
    public IEnumerator<(LedId ledId, T mapping)> GetEnumerator()
    {
        if (IsFrozen)
        {
            foreach ((LedId ledId, T mapping) entry in _frozenEntries)
                yield return entry;
        }
        else
        {
            foreach ((LedId ledId, T mapping) in _mapping)
                yield return (ledId, mapping);
        }
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    #endregion
}
