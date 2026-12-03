using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents a problem a <see cref="IRGBDeviceProvider"/> ran into without throwing.
/// </summary>
/// <remarks>
/// This includes a missing SDK or a device that failed to load.
/// </remarks>
/// <param name="Device">The id of the affected device or <c>null</c> if the problem affects the whole provider.</param>
/// <param name="Kind">The kind of the problem.</param>
/// <param name="Message">The description of the problem.</param>
/// <param name="Exception">The exception that caused the problem, if there is one.</param>
public sealed record ProviderProblem(DeviceId? Device, ProviderProblemKind Kind, string Message, Exception? Exception = null);
