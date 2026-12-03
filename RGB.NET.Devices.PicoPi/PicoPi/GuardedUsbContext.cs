using LibUsbDotNet.LibUsb;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc />
/// <summary>
/// Represents a <see cref="UsbContext"/> that cannot take the process down if it fails to initialize.
/// </summary>
/// <remarks>
/// If the constructor of <see cref="UsbContext"/> throws (e.g. libusb is not available), the finalizer of the half-built context still runs
/// and throws a <see cref="System.NullReferenceException"/> on the finalizer-thread, which ends the process.
/// </remarks>
internal sealed class GuardedUsbContext : UsbContext
{
    #region Properties & Fields

    private readonly bool _isInitialized;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="GuardedUsbContext"/> class.
    /// </summary>
    /// <exception cref="System.DllNotFoundException">libusb is not available.</exception>
    public GuardedUsbContext()
    {
        // Only reached if the base constructor succeeded
        _isInitialized = true;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void Dispose(bool disposeManagedObjects)
    {
        if (!_isInitialized) return;

        base.Dispose(disposeManagedObjects);
    }

    #endregion
}
