using System.Collections.Immutable;

namespace RGB.NET.Core;

/// <summary>
/// Represents the result of <see cref="IRGBDeviceProvider.StartAsync"/>.
/// </summary>
/// <param name="State">The state of the provider after the start.</param>
/// <param name="Devices">The devices found by the first enumeration.</param>
/// <param name="Problems">The problems that occurred during the start.</param>
public sealed record ProviderStartResult(ProviderState State, ImmutableArray<IRGBDevice> Devices, ImmutableArray<ProviderProblem> Problems);
