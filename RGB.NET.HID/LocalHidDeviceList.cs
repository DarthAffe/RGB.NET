using System;
using System.Collections.Generic;
using HidSharp;

namespace RGB.NET.HID;

/// <inheritdoc />
/// <summary>
/// Represents the HID-devices connected to this machine, as reported by <see cref="DeviceList.Local"/>.
/// </summary>
internal sealed class LocalHidDeviceList : IHidDeviceList
{
    #region Properties & Fields

    /// <summary>
    /// Gets the instance of the <see cref="LocalHidDeviceList"/>.
    /// </summary>
    public static LocalHidDeviceList Instance { get; } = new();

    #endregion

    #region Events

    /// <inheritdoc />
    public event EventHandler? Changed
    {
        add
        {
            // the wrapping delegates compare equal for the same handler, so removing works
            if (value != null)
                DeviceList.Local.Changed += value.Invoke;
        }
        remove
        {
            if (value != null)
                DeviceList.Local.Changed -= value.Invoke;
        }
    }

    #endregion

    #region Constructors

    private LocalHidDeviceList() { }

    #endregion

    #region Methods

    /// <inheritdoc />
    public IEnumerable<HidDevice> GetHidDevices() => DeviceList.Local.GetHidDevices();

    #endregion
}
