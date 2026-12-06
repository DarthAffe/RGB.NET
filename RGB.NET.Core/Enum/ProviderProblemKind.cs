namespace RGB.NET.Core;

/// <summary>
/// Represents the kind of a <see cref="ProviderProblem"/>.
/// </summary>
public enum ProviderProblemKind
{
    /// <summary>
    /// The SDK or one of its libraries was not found.
    /// </summary>
    SdkNotFound,

    /// <summary>
    /// The service of the vendor is not running or cannot be reached.
    /// </summary>
    ServiceUnavailable,

    /// <summary>
    /// The access to the SDK, service or device was denied.
    /// </summary>
    AccessDenied,

    /// <summary>
    /// A single device could not be loaded.
    /// </summary>
    DeviceFailed,

    /// <summary>
    /// The operation did not finish in time.
    /// </summary>
    Timeout,

    /// <summary>
    /// A definition in the options is invalid and was skipped, see <see cref="RGBDeviceProviderOptions.GetProblems"/>.
    /// </summary>
    InvalidConfiguration,

    /// <summary>
    /// Any other problem.
    /// </summary>
    Other
}
