using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;

namespace RGB.NET.Core.Tests.TestDevices;

/// <summary>
/// Waits for work running on other threads. Nothing depends on how long a step takes, the wall clock only bounds the wait.
/// </summary>
internal static class TestTime
{
    public static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Waits until the condition is met.
    /// </summary>
    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow + TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException();

            await Task.Delay(1);
        }
    }

    /// <summary>
    /// Advances the time step by step while the condition is met.
    /// The work may continue on another thread, so this does not rely on one step being enough.
    /// </summary>
    public static async Task AdvanceWhileAsync(FakeTimeProvider time, TimeSpan step, Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow + TIMEOUT;
        while (condition())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException();

            time.Advance(step);
            await Task.Delay(1);
        }
    }

    /// <summary>
    /// Advances the time step by step until the condition is met.
    /// </summary>
    public static Task AdvanceUntilAsync(FakeTimeProvider time, TimeSpan step, Func<bool> condition)
        => AdvanceWhileAsync(time, step, () => !condition());
}
