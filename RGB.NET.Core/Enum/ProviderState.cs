namespace RGB.NET.Core;

/// <summary>
/// Represents the state of the session of a <see cref="IRGBDeviceProvider"/>.
/// </summary>
public enum ProviderState
{
    /// <summary>
    /// The provider is not started or was stopped.
    /// </summary>
    Stopped,

    /// <summary>
    /// The provider is connecting to the SDK or service.
    /// </summary>
    Connecting,

    /// <summary>
    /// The session is established and devices are provided.
    /// </summary>
    Ready,

    /// <summary>
    /// The SDK or service could not be reached.
    /// </summary>
    /// <remarks>
    /// The provider retries as set by <see cref="RGBDeviceProviderOptions.SessionRetry"/>.
    /// </remarks>
    Unavailable,

    /// <summary>
    /// The session was lost.
    /// </summary>
    /// <remarks>
    /// The provider connects again as set by <see cref="RGBDeviceProviderOptions.SessionRetry"/>.
    /// </remarks>
    Lost,

    /// <summary>
    /// The provider is stopping.
    /// </summary>
    /// <remarks>
    /// Its devices are removed first. It is <see cref="Stopped"/> once the session is disconnected, which waits for an SDK that hangs.
    /// A disposed provider whose dispose timed out stays in this state until then.
    /// </remarks>
    Stopping
}
