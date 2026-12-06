using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options for retrying with an increasing delay.
/// </summary>
public sealed class RetryOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating whether it is retried at all.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the delay before the first retry.
    /// </summary>
    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets the factor the delay is multiplied with after each failed retry.
    /// </summary>
    public double Multiplier { get; set; } = 2;

    /// <summary>
    /// Gets or sets the longest delay between two retries.
    /// </summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(30);

    #endregion

    #region Methods

    /// <summary>
    /// Gets the delay before the specified retry.
    /// </summary>
    /// <remarks>
    /// Providers retrying parts of their session on their own, like single connections, use it to wait the same way.
    /// </remarks>
    /// <param name="attempt">The number of retries before this one.</param>
    /// <returns>The delay before the retry.</returns>
    public TimeSpan GetDelay(int attempt)
    {
        double ticks = InitialDelay.Ticks * Math.Pow(Multiplier, attempt);
        return ticks >= MaxDelay.Ticks ? MaxDelay : TimeSpan.FromTicks((long)ticks);
    }

    internal RetryOptions Clone() => (RetryOptions)MemberwiseClone();

    #endregion
}
