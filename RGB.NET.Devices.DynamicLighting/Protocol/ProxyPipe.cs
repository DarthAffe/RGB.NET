using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using RGB.NET.Devices.DynamicLighting.Native;

namespace RGB.NET.Devices.DynamicLighting;

/// <summary>
/// Represents the connection to the named pipe of the proxy.
/// </summary>
/// <remarks>
/// Reads and writes run as overlapped I/O of their own, so a read waiting for the proxy does not hold up a write.
/// The handle is not bound to the thread pool like the one of a <see cref="System.IO.Pipes.PipeStream"/>, so a write allocates nothing.
/// One thread reads, any number write one after another.
/// </remarks>
internal sealed unsafe class ProxyPipe : IDisposable
{
    #region Constants

    private const uint INFINITE = uint.MaxValue;

    private const uint BUSY_WAIT_MS = 50;

    #endregion

    #region Properties & Fields

    private readonly SafeFileHandle _handle;
    private readonly uint _writeTimeout;
    private readonly ManualResetEvent _readEvent = new(false);
    private readonly ManualResetEvent _writeEvent = new(false);
    private readonly NativeOverlapped* _readOverlapped;
    private readonly NativeOverlapped* _writeOverlapped;
    private readonly Lock _writeLock = new();

    // Taken to start and to cancel I/O, so nothing starts after the cancel
    private readonly Lock _ioLock = new();
    private bool _isCanceled;
    private bool _isDisposed;

    #endregion

    #region Constructors

    private ProxyPipe(SafeFileHandle handle, TimeSpan writeTimeout)
    {
        this._handle = handle;
        this._writeTimeout = ToMilliseconds(writeTimeout);

        _readOverlapped = (NativeOverlapped*)NativeMemory.AllocZeroed((nuint)sizeof(NativeOverlapped));
        _writeOverlapped = (NativeOverlapped*)NativeMemory.AllocZeroed((nuint)sizeof(NativeOverlapped));
        _readOverlapped->EventHandle = _readEvent.SafeWaitHandle.DangerousGetHandle();
        _writeOverlapped->EventHandle = _writeEvent.SafeWaitHandle.DangerousGetHandle();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Connects to the pipe of the proxy.
    /// </summary>
    /// <param name="pipeName">The name of the pipe, without "\\.\pipe\".</param>
    /// <param name="connectTimeout">The time to wait while all instances of the pipe are taken.</param>
    /// <param name="writeTimeout">The time a write may take, a proxy that does not read for that long is lost.</param>
    /// <param name="cancellationToken">The token to cancel the connect.</param>
    /// <returns>The connected pipe.</returns>
    /// <exception cref="IOException">The proxy is not running, did not accept the connection in time or the pipe belongs to another user.</exception>
    public static ProxyPipe Connect(string pipeName, TimeSpan connectTimeout, TimeSpan writeTimeout, CancellationToken cancellationToken)
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        SecurityIdentifier user = identity.User ?? throw new IOException("The user of the process is not known, so the pipe of the Dynamic Lighting proxy cannot be checked.");
        return Connect(pipeName, connectTimeout, writeTimeout, user, cancellationToken);
    }

    /// <summary>
    /// Connects to the pipe of the proxy, if it belongs to the specified user.
    /// </summary>
    /// <param name="pipeName">The name of the pipe, without "\\.\pipe\".</param>
    /// <param name="connectTimeout">The time to wait while all instances of the pipe are taken.</param>
    /// <param name="writeTimeout">The time a write may take, a proxy that does not read for that long is lost.</param>
    /// <param name="owner">The user the pipe has to belong to.</param>
    /// <param name="cancellationToken">The token to cancel the connect.</param>
    /// <returns>The connected pipe.</returns>
    /// <exception cref="IOException">The proxy is not running, did not accept the connection in time or the pipe belongs to another user.</exception>
    internal static ProxyPipe Connect(string pipeName, TimeSpan connectTimeout, TimeSpan writeTimeout, SecurityIdentifier owner, CancellationToken cancellationToken)
    {
        string path = $@"\\.\pipe\{pipeName}";
        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            SafeFileHandle handle = _Kernel32.CreateFile(path, _Kernel32.GENERIC_READ | _Kernel32.GENERIC_WRITE, 0, 0, _Kernel32.OPEN_EXISTING,
                                                         _Kernel32.FILE_FLAG_OVERLAPPED | _Kernel32.SECURITY_SQOS_PRESENT | _Kernel32.SECURITY_IDENTIFICATION, 0);
            if (!handle.IsInvalid)
            {
                try
                {
                    CheckOwner(handle, pipeName, owner);
                }
                catch
                {
                    handle.Dispose();
                    throw;
                }

                return new ProxyPipe(handle, writeTimeout);
            }

            int error = Marshal.GetLastPInvokeError();
            handle.Dispose();

            if (error == _Kernel32.ERROR_FILE_NOT_FOUND)
                throw new IOException($"The Dynamic Lighting proxy is not running, there is no pipe '{pipeName}'.", new Win32Exception(error));

            if (error != _Kernel32.ERROR_PIPE_BUSY)
                throw new IOException($"Failed to open the pipe '{pipeName}' of the Dynamic Lighting proxy.", new Win32Exception(error));

            // All instances are taken, the proxy creates the next one right away
            TimeSpan remaining = connectTimeout - Stopwatch.GetElapsedTime(start);
            if ((connectTimeout != Timeout.InfiniteTimeSpan) && (remaining <= TimeSpan.Zero))
                throw new IOException($"The Dynamic Lighting proxy did not accept the connection within {connectTimeout}.", new Win32Exception(error));

            uint wait = connectTimeout == Timeout.InfiniteTimeSpan ? BUSY_WAIT_MS : Math.Clamp(ToMilliseconds(remaining), 1, BUSY_WAIT_MS);
            _Kernel32.WaitNamedPipe(path, wait);
        }
    }

    // The pipe name is not reserved, any process can create it while the proxy does not run, the proxy makes its user the owner
    private static void CheckOwner(SafeFileHandle handle, string pipeName, SecurityIdentifier expected)
    {
        nint owner;
        nint descriptor;
        int error = _Advapi32.GetSecurityInfo(handle, _Advapi32.SE_KERNEL_OBJECT, _Advapi32.OWNER_SECURITY_INFORMATION, &owner, null, null, null, &descriptor);
        if (error != 0) throw new IOException($"Failed to read the owner of the pipe '{pipeName}'.", new Win32Exception(error));

        try
        {
            if (new SecurityIdentifier(owner) != expected)
                throw new IOException($"The pipe '{pipeName}' belongs to another user, it is not the Dynamic Lighting proxy of this one.");
        }
        finally
        {
            _Kernel32.LocalFree(descriptor);
        }
    }

    /// <summary>
    /// Reads what the proxy sent.
    /// </summary>
    /// <remarks>
    /// It waits until there is something.
    /// Only one thread may read.
    /// </remarks>
    /// <param name="buffer">The buffer to read into.</param>
    /// <returns>The number of bytes read, 0 if the proxy closed the pipe.</returns>
    /// <exception cref="IOException">The read failed or the pipe was canceled.</exception>
    public int Read(Span<byte> buffer)
    {
        fixed (byte* data = buffer)
        {
            lock (_ioLock)
            {
                ThrowIfCanceled();
                if (!_Kernel32.ReadFile(_handle, data, buffer.Length, null, _readOverlapped) && !IsPending(out int error))
                    return IsClosed(error) ? 0 : throw CreateException("Failed to read from the Dynamic Lighting proxy.", error);
            }

            if (!_Kernel32.GetOverlappedResult(_handle, _readOverlapped, out int read, true))
            {
                int error = Marshal.GetLastPInvokeError();
                return IsClosed(error) ? 0 : throw CreateException("Failed to read from the Dynamic Lighting proxy.", error);
            }

            return read;
        }
    }

    /// <summary>
    /// Writes the specified data.
    /// </summary>
    /// <remarks>
    /// Writes of several threads happen one after another.
    /// </remarks>
    /// <param name="data">The data.</param>
    /// <exception cref="IOException">The write failed, did not complete in time or the pipe was canceled.</exception>
    public void Write(ReadOnlySpan<byte> data)
    {
        lock (_writeLock)
        {
            fixed (byte* start = data)
            {
                int offset = 0;
                while (offset < data.Length)
                {
                    lock (_ioLock)
                    {
                        ThrowIfCanceled();
                        if (!_Kernel32.WriteFile(_handle, start + offset, data.Length - offset, null, _writeOverlapped) && !IsPending(out int error))
                            throw CreateException("Failed to write to the Dynamic Lighting proxy.", error);
                    }

                    offset += WaitForWrite();
                }
            }
        }
    }

    private int WaitForWrite()
    {
        if (_Kernel32.GetOverlappedResultEx(_handle, _writeOverlapped, out int written, _writeTimeout, false)) return written;

        int error = Marshal.GetLastPInvokeError();
        if (error != _Kernel32.WAIT_TIMEOUT) throw CreateException("Failed to write to the Dynamic Lighting proxy.", error);

        // The buffer has to stay untouched until the canceled write is done
        _Kernel32.CancelIoEx(_handle, _writeOverlapped);
        _Kernel32.GetOverlappedResult(_handle, _writeOverlapped, out _, true);
        throw new IOException($"The Dynamic Lighting proxy did not take the data within {_writeTimeout} ms.");
    }

    /// <summary>
    /// Cancels the running read and write and fails all later ones.
    /// </summary>
    /// <remarks>
    /// It is safe to call from any thread and more than once.
    /// </remarks>
    public void Cancel()
    {
        lock (_ioLock)
        {
            if (_isCanceled) return;
            _isCanceled = true;

            _Kernel32.CancelIoEx(_handle, null);
        }
    }

    private void ThrowIfCanceled()
    {
        if (_isCanceled) throw new IOException("The connection to the Dynamic Lighting proxy is closed.");
    }

    private static bool IsPending(out int error)
    {
        error = Marshal.GetLastPInvokeError();
        return error == _Kernel32.ERROR_IO_PENDING;
    }

    private static bool IsClosed(int error) => error is _Kernel32.ERROR_BROKEN_PIPE or _Kernel32.ERROR_PIPE_NOT_CONNECTED;

    private IOException CreateException(string message, int error)
        => _isCanceled ? new IOException("The connection to the Dynamic Lighting proxy is closed.", new Win32Exception(error))
                       : new IOException(message, new Win32Exception(error));

    private static uint ToMilliseconds(TimeSpan time)
        => time == Timeout.InfiniteTimeSpan ? INFINITE : (uint)Math.Clamp(Math.Ceiling(time.TotalMilliseconds), 0, INFINITE - 1);

    /// <summary>
    /// Closes the pipe.
    /// </summary>
    /// <remarks>
    /// The reading thread has to be done, a running write is waited for.
    /// </remarks>
    public void Dispose()
    {
        Cancel();

        lock (_writeLock)
        {
            if (_isDisposed) return;
            _isDisposed = true;

            _handle.Dispose();
            NativeMemory.Free(_readOverlapped);
            NativeMemory.Free(_writeOverlapped);
            _readEvent.Dispose();
            _writeEvent.Dispose();
        }
    }

    #endregion
}
