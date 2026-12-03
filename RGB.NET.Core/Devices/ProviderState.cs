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
    /// The provider retries while watching is enabled.
    /// </remarks>
    Unavailable,

    /// <summary>
    /// The session was lost.
    /// </summary>
    /// <remarks>
    /// The provider tries to connect again.
    /// </remarks>
    Lost
}
