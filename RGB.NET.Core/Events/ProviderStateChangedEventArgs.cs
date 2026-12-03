using System;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents the information supplied with a <see cref="IRGBDeviceProvider.StateChanged"/>-event.
/// </summary>
public sealed class ProviderStateChangedEventArgs : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// Gets the state before the change.
    /// </summary>
    public ProviderState OldState { get; }

    /// <summary>
    /// Gets the state after the change.
    /// </summary>
    public ProviderState NewState { get; }

    /// <summary>
    /// Gets the problem that caused the change, if there is one.
    /// </summary>
    public ProviderProblem? Problem { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ProviderStateChangedEventArgs"/> class.
    /// </summary>
    /// <param name="oldState">The state before the change.</param>
    /// <param name="newState">The state after the change.</param>
    /// <param name="problem">The problem that caused the change, if there is one.</param>
    public ProviderStateChangedEventArgs(ProviderState oldState, ProviderState newState, ProviderProblem? problem = null)
    {
        this.OldState = oldState;
        this.NewState = newState;
        this.Problem = problem;
    }

    #endregion
}
