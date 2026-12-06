using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Holds the provider connected for every provider type whose SDK allows only one session per process.
/// </summary>
internal static class ExclusiveSessions
{
    #region Properties & Fields

    private static readonly ConcurrentDictionary<Type, object> _owners = new();

    #endregion

    #region Methods

    /// <summary>
    /// Takes the session of the type of the specified provider.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="owner">The provider having the session.</param>
    /// <returns><c>true</c> if the provider has the session; <c>false</c> if another provider of its type has it.</returns>
    internal static bool TryAcquire(object provider, out object owner)
    {
        owner = _owners.GetOrAdd(provider.GetType(), provider);
        return ReferenceEquals(owner, provider);
    }

    /// <summary>
    /// Releases the session of the type of the specified provider, if the provider has it.
    /// </summary>
    /// <param name="provider">The provider.</param>
    internal static void Release(object provider) => _owners.TryRemove(new KeyValuePair<Type, object>(provider.GetType(), provider));

    #endregion
}
