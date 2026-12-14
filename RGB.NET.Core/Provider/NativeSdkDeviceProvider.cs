using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Core.Provider;

/// <inheritdoc />
/// <summary>
/// Represents the base of device-providers using the native library of a vendor SDK.
/// </summary>
/// <remarks>
/// The library is loaded before the first connect of the session and freed after the provider stopped.
/// It stays loaded while the session reconnects.
/// </remarks>
/// <typeparam name="TOptions">The type of the options of the provider.</typeparam>
/// <typeparam name="TDescriptor">The type of the descriptors the watcher of the provider reports.</typeparam>
public abstract class NativeSdkDeviceProvider<TOptions, TDescriptor> : RGBDeviceProvider<TOptions, TDescriptor>
    where TOptions : NativeSdkProviderOptions
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the default locations of the native library.
    /// </summary>
    /// <remarks>
    /// The <see cref="NativeSdkProviderOptions.LibrarySearchPaths"/> are probed before them.
    /// </remarks>
    protected abstract NativeLibraryCandidates LibraryCandidates { get; }

    private volatile NativeLibraryHandle? _library;
    /// <summary>
    /// Gets the loaded native library.
    /// </summary>
    /// <remarks>
    /// It is available from <see cref="RGBDeviceProvider{TOptions,TDescriptor}.ConnectSessionAsync"/> until the provider stopped.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The library is not loaded.</exception>
    protected NativeLibraryHandle Library => _library ?? throw new InvalidOperationException($"The native library of provider '{Name}' is not loaded.");

    /// <summary>
    /// Gets a bool indicating whether the native library is freed after the provider stopped.
    /// </summary>
    /// <remarks>
    /// SDKs that keep threads running after their shutdown crash the process when they are freed. They keep it loaded until the process exits instead.
    /// </remarks>
    protected virtual bool FreeLibraryOnStop => true;

    /// <summary>
    /// Gets a bool indicating whether the native library is freed and loaded again before every new session, like after the session was lost.
    /// </summary>
    /// <remarks>
    /// For SDKs without a disconnect that keep the state of the old session until they are freed.
    /// It is only freed while nothing uses it: the update-loops wait for their writes before the session is disconnected.
    /// </remarks>
    protected virtual bool ReloadLibraryOnReconnect => false;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NativeSdkDeviceProvider{TOptions,TDescriptor}"/> class.
    /// </summary>
    /// <param name="name">The name of the provider. It is also the <see cref="DeviceId.Provider"/> of its devices and cannot contain ':'.</param>
    /// <param name="options">The options of the provider. They are copied, so later changes have no effect.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    /// <exception cref="ArgumentException">The name or an option is invalid.</exception>
    protected NativeSdkDeviceProvider(string name, TOptions options, ILoggerFactory? loggerFactory = null)
        : base(name, options, loggerFactory)
    { }

    #endregion

    #region Methods

    private protected override void OnConnecting()
    {
        NativeLibraryHandle? loaded = _library;
        if (loaded != null)
        {
            if (!ReloadLibraryOnReconnect) return;

            _library = null;
            loaded.Dispose();
            Logger.NativeLibraryFreed(Name, loaded.Path);
        }

        NativeLibraryHandle library = NativeSdkLoader.Load(LibraryCandidates, Options.LibrarySearchPaths);
        _library = library;
        Logger.NativeLibraryLoaded(Name, library.Path);
    }

    private protected override void OnStopped()
    {
        NativeLibraryHandle? library = _library;
        if (library == null) return;

        _library = null;
        if (FreeLibraryOnStop)
        {
            library.Dispose();
            Logger.NativeLibraryFreed(Name, library.Path);
        }
        else
        {
            // Closed without releasing, so the module stays loaded
            library.SetHandleAsInvalid();
            Logger.NativeLibraryKeptLoaded(Name, library.Path);
        }
    }

    #endregion
}
