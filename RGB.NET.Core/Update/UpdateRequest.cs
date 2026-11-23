namespace RGB.NET.Core;

/// <summary>
/// Represents an update requested by an <see cref="IUpdateTrigger"/>.
/// </summary>
/// <param name="Flags">The options of the update.</param>
public readonly record struct UpdateRequest(UpdateFlags Flags = UpdateFlags.None);

/// <summary>
/// Represents the handler of the <see cref="IUpdateTrigger.UpdateRequested"/>-event.
/// </summary>
/// <param name="sender">The trigger requesting the update.</param>
/// <param name="request">The requested update.</param>
public delegate void UpdateRequestedHandler(IUpdateTrigger sender, in UpdateRequest request);
