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

    // Never disposed, a late wake must not throw
    private readonly AutoResetEvent _wake = new(false);

    private readonly ITimer? _timer;

    // Created by the first timeout, a waiter that is only woken does not need one
    private bool _tryWaitableTimer;
    private NativeWaitHandle? _waitableTimer;
    private WaitHandle[]? _waitHandles;

    private TimeSpan _timeout = Timeout.InfiniteTimeSpan;

    // 1 while a wake is not consumed, further wakes skip the event
    private int _isWakePending;

    /// <summary>
    /// Gets a bool indicating whether a high resolution waitable timer is used.
    /// </summary>
    /// <remarks>
    /// It is created by the first <see cref="Arm"/> with a timeout.
    /// </remarks>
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
        else
            _tryWaitableTimer = OperatingSystem.IsWindows();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the timeout of the next <see cref="Wait"/>.
    /// </summary>
    /// <remarks>
    /// Must be called on the waiting thread.
    /// </remarks>
    /// <param name="timeout">The positive timeout, or <see cref="Timeout.InfiniteTimeSpan"/> to wait only for <see cref="Wake"/>.</param>
    public void Arm(TimeSpan timeout)
    {
        if (_tryWaitableTimer && (timeout != Timeout.InfiniteTimeSpan))
            CreateWaitableTimer();

        if (_timer != null)
            _timer.Change(timeout, Timeout.InfiniteTimeSpan);
        else if (_waitableTimer != null)
        {
            if (timeout == Timeout.InfiniteTimeSpan)
                CancelWaitableTimer(_waitableTimer.SafeWaitHandle);
            else
            {
                // Negative values are relative, in 100ns units like TimeSpan ticks
                long dueTime = -timeout.Ticks;
                SetWaitableTimer(_waitableTimer.SafeWaitHandle, dueTime, 0, 0, 0, false);
            }
        }
        else
            _timeout = timeout;
    }

    private void CreateWaitableTimer()
    {
        _tryWaitableTimer = false;

        // The high resolution flag needs Windows 10 1803, older versions use the regular wait
        SafeWaitHandle handle = CreateWaitableTimerEx(0, 0, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        if (handle.IsInvalid)
            handle.Dispose();
        else
        {
            _waitableTimer = new NativeWaitHandle(handle);
            _waitHandles = [_waitableTimer, _wake];
        }
    }

    /// <summary>
    /// Waits until the armed timeout is reached or <see cref="Wake"/> is called.
    /// </summary>
    /// <remarks>
    /// Can return early.
    /// A wake that happened since the last wait ends the next one right away, so no wake is lost.
    /// The waiting thread checks for work after this returns, which covers the wakes that came in since.
    /// </remarks>
    public void Wait()
    {
        if (_waitHandles != null)
            WaitHandle.WaitAny(_waitHandles);
        else if (_timer != null)
            _wake.WaitOne();
        else
            _wake.WaitOne((int)Math.Min(int.MaxValue, Math.Ceiling(_timeout.TotalMilliseconds)));

        // Full fence, so the following check for work cannot miss a wake that skipped the event
        Interlocked.Exchange(ref _isWakePending, 0);
    }

    /// <summary>
    /// Wakes up the waiting thread.
    /// </summary>
    /// <remarks>
    /// Only the first wake since the last <see cref="Wait"/> or <see cref="Reset"/> sets the event.
    /// </remarks>
    public void Wake()
    {
        if (Interlocked.Exchange(ref _isWakePending, 1) == 0)
            _wake.Set();
    }

    /// <summary>
    /// Drops a wake that happened since the last wait.
    /// </summary>
    /// <remarks>
    /// Called by the waiting thread before it checks for work. The check covers the dropped wake.
    /// </remarks>
    public void Reset()
    {
        // Event first, a wake in between is covered by the check
        _wake.Reset();
        Interlocked.Exchange(ref _isWakePending, 0);
    }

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

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CancelWaitableTimer(SafeWaitHandle timer);

    #endregion

    private sealed class NativeWaitHandle : WaitHandle
    {
        public NativeWaitHandle(SafeWaitHandle handle)
        {
            this.SafeWaitHandle = handle;
        }
    }
}
