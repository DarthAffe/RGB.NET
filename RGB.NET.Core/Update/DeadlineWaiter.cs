using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace RGB.NET.Core;

/// <summary>
/// Waits until a timeout is reached or <see cref="Wake"/> is called.
/// </summary>
/// <remarks>
/// On Windows the system clock is waited on with a high resolution waitable timer, elsewhere with a monotonic wait.
/// Other time providers are waited on with their own timer.
/// </remarks>
internal sealed partial class DeadlineWaiter : IDisposable
{
    #region Constants

    private const uint CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x00000002;
    private const uint TIMER_ALL_ACCESS = 0x001F0003;

    #endregion

    #region Properties & Fields

    // never disposed, a late wake must not throw
    private readonly AutoResetEvent _wake = new(false);

    private readonly ITimer? _timer;
    private readonly NativeWaitHandle? _waitableTimer;
    private readonly WaitHandle[]? _waitHandles;

    private TimeSpan _timeout;

    /// <summary>
    /// Gets a bool indicating if a high resolution waitable timer is used.
    /// </summary>
    public bool IsHighResolution => _waitableTimer != null;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DeadlineWaiter"/> class.
    /// </summary>
    /// <param name="timeProvider">The time provider the timeouts are based on.</param>
    public DeadlineWaiter(TimeProvider timeProvider)
    {
        if (timeProvider != TimeProvider.System)
            _timer = timeProvider.CreateTimer(static state => ((AutoResetEvent)state!).Set(), _wake, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        else if (OperatingSystem.IsWindows())
        {
            // the high resolution flag needs Windows 10 1803, older versions fall back to the regular wait
            SafeWaitHandle handle = CreateWaitableTimerEx(0, 0, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
            if (handle.IsInvalid)
                handle.Dispose();
            else
            {
                _waitableTimer = new NativeWaitHandle(handle);
                _waitHandles = [_waitableTimer, _wake];
            }
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the timeout of the next <see cref="Wait"/>. Must be called on the waiting thread.
    /// </summary>
    /// <param name="timeout">The positive timeout.</param>
    public void Arm(TimeSpan timeout)
    {
        if (_timer != null)
            _timer.Change(timeout, Timeout.InfiniteTimeSpan);
        else if (_waitableTimer != null)
        {
            // negative values are relative, in 100ns units like TimeSpan ticks
            long dueTime = -timeout.Ticks;
            SetWaitableTimer(_waitableTimer.SafeWaitHandle, dueTime, 0, 0, 0, false);
        }
        else
            _timeout = timeout;
    }

    /// <summary>
    /// Waits until the armed timeout is reached or <see cref="Wake"/> is called. Can return early.
    /// </summary>
    public void Wait()
    {
        if (_waitHandles != null)
            WaitHandle.WaitAny(_waitHandles);
        else if (_timer != null)
            _wake.WaitOne();
        else
            _wake.WaitOne((int)Math.Min(int.MaxValue, Math.Ceiling(_timeout.TotalMilliseconds)));
    }

    /// <summary>
    /// Wakes up the waiting thread.
    /// </summary>
    public void Wake() => _wake.Set();

    /// <inheritdoc />
    public void Dispose()
    {
        _timer?.Dispose();
        _waitableTimer?.Dispose();
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true)]
    private static partial SafeWaitHandle CreateWaitableTimerEx(nint timerAttributes, nint timerName, uint flags, uint desiredAccess);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWaitableTimer(SafeWaitHandle timer, in long dueTime, int period, nint completionRoutine, nint completionRoutineArgument, [MarshalAs(UnmanagedType.Bool)] bool resume);

    #endregion

    private sealed class NativeWaitHandle : WaitHandle
    {
        public NativeWaitHandle(SafeWaitHandle handle)
        {
            this.SafeWaitHandle = handle;
        }
    }
}
