using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Core.Provider;

/// <inheritdoc />
/// <summary>
/// Represents the base of device providers using the native library of a vendor SDK.
/// The library is loaded before the first connect of the session and freed after the provider stopped, so it stays loaded while the session reconnects.
/// </summary>
/// <typeparam name="TOptions">The type of the options of the provider.</typeparam>
/// <typeparam name="TDescriptor">The type of the descriptors the watcher of the provider reports.</typeparam>
public abstract class NativeSdkDeviceProvider<TOptions, TDescriptor> : RGBDeviceProvider<TOptions, TDescriptor>
    where TOptions : NativeSdkProviderOptions
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private volatile NativeLibraryHandle? _library;

    /// <summary>
    /// Gets the default locations of the native library. The <see cref="NativeSdkProviderOptions.LibrarySearchPaths"/> are probed before them.
    /// </summary>
    protected abstract NativeLibraryCandidates LibraryCandidates { get; }

    /// <summary>
    /// Gets the loaded native library. It's available from <see cref="RGBDeviceProvider{TOptions,TDescriptor}.ConnectSessionAsync"/> until the provider stopped.
    /// </summary>
    /// <exception cref="InvalidOperationException">The library isn't loaded.</exception>
    protected NativeLibraryHandle Library => _library ?? throw new InvalidOperationException($"The native library of provider '{Name}' isn't loaded.");

    /// <summary>
    /// Gets a value indicating whether the native library is freed after the provider stopped.
    /// SDKs that keep threads running after their shutdown crash the process when they are freed, they keep it loaded until the process exits instead.
    /// </summary>
    protected virtual bool FreeLibraryOnStop => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NativeSdkDeviceProvider{TOptions,TDescriptor}"/> class.
    /// </summary>
    /// <param name="name">The name of the provider. It's also the <see cref="DeviceId.Provider"/> of its devices and can't contain ':'.</param>
    /// <param name="options">The options of the provider. They are copied, so later changes have no effect.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    /// <exception cref="ArgumentException">The name or an option is invalid.</exception>
    protected NativeSdkDeviceProvider(string name, TOptions options, ILoggerFactory? loggerFactory = null)
        : base(name, options, loggerFactory)
    { }

    #endregion

    #region Methods

    private protected override void OnConnecting()
    {
        if (_library != null) return;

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
            // the handle is closed without releasing it, so the module stays loaded
            library.SetHandleAsInvalid();
            Logger.NativeLibraryKeptLoaded(Name, library.Path);
        }
    }

    #endregion
}
