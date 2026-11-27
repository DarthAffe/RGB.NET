using System;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a queue as the <see cref="DeviceUpdateLoop"/> sees it.
/// </summary>
internal interface IUpdateLoopQueue
{
    /// <summary>
    /// Gets the name used in logs.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the minimum time between two writes of this queue, <c>null</c> if only the limit of the loop applies.
    /// </summary>
    TimeSpan? MinUpdateInterval { get; }

    /// <summary>
    /// Gets a value indicating whether there are changes to write.
    /// </summary>
    bool HasPendingUpdate { get; }

    /// <summary>
    /// Gets a value indicating whether the queue isn't written at the moment, for example because its device is disconnected.
    /// </summary>
    bool IsPaused { get; }

    /// <summary>
    /// Gets the device written by this queue, <c>null</c> if it isn't used by a device.
    /// </summary>
    RGBDevice? Device { get; }

    /// <summary>
    /// Writes the pending changes.
    /// </summary>
    /// <param name="isHeartbeat">A value indicating whether the write is a keep-alive.</param>
    /// <returns>The result of the write.</returns>
    UpdateResult Process(bool isHeartbeat);
}
