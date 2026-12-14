using System;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Marks the threads that are raising an event of a provider or one of its devices.
/// </summary>
/// <remarks>
/// A synchronous dispose, start or stop from such a handler would wait for the thread it runs on, so it throws instead.
/// </remarks>
internal static class ProviderEventScope
{
    #region Properties & Fields

    [ThreadStatic]
    private static int _depth;

    /// <summary>
    /// Gets a bool indicating whether the current thread is raising an event of a provider or one of its devices.
    /// </summary>
    public static bool IsActive => _depth > 0;

    #endregion

    #region Methods

    /// <summary>
    /// Marks the current thread until the returned scope is disposed.
    /// </summary>
    /// <remarks>
    /// Scopes can be nested.
    /// </remarks>
    /// <returns>The scope.</returns>
    public static Scope Enter()
    {
        _depth++;
        return new Scope();
    }

    /// <summary>
    /// Throws if the current thread is raising an event of a provider or one of its devices.
    /// </summary>
    /// <param name="operation">What cannot be done, used in the message, e.g. "The surface cannot be disposed".</param>
    /// <param name="asyncMethod">The name of the method to await instead.</param>
    /// <exception cref="InvalidOperationException">The current thread is raising an event of a provider or one of its devices.</exception>
    public static void ThrowIfActive(string operation, string asyncMethod)
    {
        if (IsActive)
            throw new InvalidOperationException($"{operation} synchronously from a handler of a provider or device event, it would wait for the thread the handler runs on. Await {asyncMethod} instead.");
    }

    #endregion

    /// <summary>
    /// Represents the marking of the current thread.
    /// </summary>
    public readonly ref struct Scope
    {
        /// <summary>
        /// Removes the marking of the current thread.
        /// </summary>
#pragma warning disable CA1822 // Using needs an instance Dispose
        public void Dispose() => _depth--;
#pragma warning restore CA1822
    }
}
