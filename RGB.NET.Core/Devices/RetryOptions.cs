using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options for retrying with an increasing delay.
/// </summary>
public sealed class RetryOptions
{
    #region Properties & Fields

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
}
