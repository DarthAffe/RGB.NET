namespace RGB.NET.Core;

/// <summary>
/// Represents the kind of a <see cref="ProviderProblem"/>.
/// </summary>
public enum ProviderProblemKind
{
    /// <summary>
    /// The SDK or one of its libraries wasn't found.
    /// </summary>
    SdkNotFound,

    /// <summary>
    /// The service of the vendor isn't running or can't be reached.
    /// </summary>
    ServiceUnavailable,

    /// <summary>
    /// The access to the SDK, service or device was denied.
    /// </summary>
    AccessDenied,

    /// <summary>
    /// A single device couldn't be loaded.
    /// </summary>
    DeviceFailed,

    /// <summary>
    /// The operation didn't finish in time.
    /// </summary>
    Timeout,

    /// <summary>
    /// Any other problem.
    /// </summary>
    Other
}
