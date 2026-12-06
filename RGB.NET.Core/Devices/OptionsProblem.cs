namespace RGB.NET.Core;

/// <summary>
/// Represents a problem in the options of a <see cref="IRGBDeviceProvider"/>.
/// </summary>
/// <remarks>
/// A problem in a definition only skips that definition. Any other problem keeps the provider from being created.
/// </remarks>
/// <param name="Definition">The definition of a device or connection the problem is in, or <c>null</c> if it is in the options themselves.</param>
/// <param name="Property">The property with the problem. It is a property of the definition if there is one, otherwise of the options, like "Watch.PollInterval".</param>
/// <param name="Message">The description of the problem.</param>
public sealed record OptionsProblem(object? Definition, string Property, string Message);
