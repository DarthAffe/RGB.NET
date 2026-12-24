using System;
using System.Collections.Concurrent;

namespace RGB.NET.Devices.Network;

/// <summary>
/// Represents the addresses something was already logged for, so it is logged once and not with every poll.
/// </summary>
internal sealed class ReportedAddresses
{
    #region Properties & Fields

    private readonly ConcurrentDictionary<string, bool> _addresses = new(StringComparer.OrdinalIgnoreCase);

    #endregion

    #region Methods

    /// <summary>
    /// Adds the specified address.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns><c>true</c> if the address was not reported yet; otherwise, <c>false</c>.</returns>
    internal bool Add(string address) => _addresses.TryAdd(address, true);

    /// <summary>
    /// Removes the specified address, so it is reported again the next time.
    /// </summary>
    /// <param name="address">The address.</param>
    internal void Remove(string address) => _addresses.TryRemove(address, out _);

    /// <summary>
    /// Removes all addresses.
    /// </summary>
    internal void Clear() => _addresses.Clear();

    #endregion
}