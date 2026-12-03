namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the result of writing an <see cref="UpdateBatch{TKey}"/> to a device.
/// </summary>
public enum UpdateResult
{
    /// <summary>
    /// The batch was written.
    /// </summary>
    Ok,

    /// <summary>
    /// The batch was not written.
    /// </summary>
    /// <remarks>
    /// The changes are kept for the next update and it counts as a failure.
    /// </remarks>
    Retry,

    /// <summary>
    /// The device is gone and moves to <c>Disconnected</c>.
    /// </summary>
    DeviceGone,

    /// <summary>
    /// The session to the SDK or service is lost and the provider moves to <c>Lost</c>.
    /// </summary>
    SessionLost
}
