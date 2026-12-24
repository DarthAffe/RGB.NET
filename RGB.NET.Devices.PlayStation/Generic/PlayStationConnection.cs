using System;
using System.Threading;
using HidSharp;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.PlayStation;

/// <summary>
/// Represents the connection to a PlayStation controller.
/// </summary>
/// <remarks>
/// The controller is opened with the first write. It is closed after a failed one and when the control is released, the next write opens it again.
/// On Windows the reports are written through a <see cref="HidRawWriter"/>, through HidSharp if it cannot be opened and on other platforms.
/// </remarks>
internal sealed class PlayStationConnection : IDisposable
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly HidDevice _device;

    private readonly ILogger _logger;
    private readonly string _provider;

    private HidRawWriter? _rawWriter;
    private HidStream? _stream;
    private bool _isDisposed;

    /// <summary>
    /// Gets a bool indicating whether the controller is open.
    /// </summary>
    internal bool IsOpen
    {
        get
        {
            lock (_lock)
                return (_rawWriter != null) || (_stream != null);
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PlayStationConnection"/> class.
    /// </summary>
    /// <param name="device">The HID-interface of the controller.</param>
    /// <param name="logger">The logger of the provider.</param>
    /// <param name="provider">The name of the provider.</param>
    internal PlayStationConnection(HidDevice device, ILogger logger, string provider)
    {
        this._device = device;
        this._logger = logger;
        this._provider = provider;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens the controller if it is not open.
    /// </summary>
    /// <returns><c>true</c> if it was opened now; <c>false</c> if it was open already.</returns>
    /// <exception cref="ObjectDisposedException">The connection is disposed.</exception>
    /// <exception cref="System.IO.IOException">The controller cannot be opened.</exception>
    internal bool Open()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if ((_rawWriter != null) || (_stream != null)) return false;

            if (OperatingSystem.IsWindows())
            {
                _rawWriter = HidRawWriter.TryOpen(_device.DevicePath, out int errorCode);
                if (_rawWriter != null) return true;

                _logger.SynchronousHandleUnavailable(_provider, _device.DevicePath, errorCode);
            }

            _stream = _device.Open();
            return true;
        }
    }

    /// <summary>
    /// Writes the specified report. If it fails the controller is closed.
    /// </summary>
    /// <param name="report">The report, starting with the report id.</param>
    /// <exception cref="ObjectDisposedException">The connection is disposed.</exception>
    /// <exception cref="InvalidOperationException">The controller is not open.</exception>
    /// <exception cref="System.IO.IOException">The report cannot be written.</exception>
    internal void Write(byte[] report)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            try
            {
                if (OperatingSystem.IsWindows() && (_rawWriter != null))
                    _rawWriter.Write(report);
                else if (_stream != null)
                    _stream.Write(report);
                else
                    throw new InvalidOperationException("The controller is not open.");
            }
            catch
            {
                Close();
                throw;
            }
        }
    }

    /// <summary>
    /// Closes the controller, it can be opened again.
    /// </summary>
    internal void Close()
    {
        lock (_lock)
        {
            if (OperatingSystem.IsWindows())
                _rawWriter?.Dispose();

            _stream?.Dispose();

            _rawWriter = null;
            _stream = null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed) return;

            _isDisposed = true;
            Close();
        }
    }

    #endregion
}
