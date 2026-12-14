using System;
using System.Threading;

namespace RGB.NET.HID;

/// <summary>
/// Holds the device list used by the watchers that are not given one in their options.
/// </summary>
/// <remarks>
/// It is the HID-devices of this machine. Tests of the providers replace it, since the providers create their watchers themselves.
/// </remarks>
internal static class HidDeviceLists
{
    #region Properties & Fields

    private static IHidDeviceList _current = LocalHidDeviceList.Instance;
    /// <summary>
    /// Gets the device list new watchers use.
    /// </summary>
    internal static IHidDeviceList Current => Volatile.Read(ref _current);

    #endregion

    #region Methods

    /// <summary>
    /// Replaces the device list until the returned scope is disposed.
    /// </summary>
    /// <remarks>
    /// Watchers created before keep the one they got.
    /// </remarks>
    /// <param name="deviceList">The device list new watchers use.</param>
    /// <returns>The scope restoring the previous device list.</returns>
    internal static IDisposable Replace(IHidDeviceList deviceList)
    {
        ArgumentNullException.ThrowIfNull(deviceList);

        IHidDeviceList previous = Interlocked.Exchange(ref _current, deviceList);
        return new Scope(deviceList, previous);
    }

    #endregion

    private sealed class Scope(IHidDeviceList deviceList, IHidDeviceList previous) : IDisposable
    {
        #region Methods

        public void Dispose() => Interlocked.CompareExchange(ref _current, previous, deviceList);

        #endregion
    }
}
