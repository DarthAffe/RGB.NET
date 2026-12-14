using System;
using System.Collections.Generic;
using HidSharp;
using RGB.NET.Devices.PlayStation;

namespace RGB.NET.Devices.Tests.PlayStation;

/// <summary>
/// A PlayStation controller recording the reports written to it.
/// </summary>
/// <param name="productId">The product id of the controller.</param>
/// <param name="path">The device path.</param>
/// <param name="reportLength">The longest output report, 78 or more is bluetooth.</param>
internal sealed class TestPlayStationController(int productId, string path, int reportLength)
    : ScriptedHidDevice(PlayStationDeviceDefinitions.VENDOR_ID, productId, path, reportLength)
{
    #region Constants

    public const int DUALSHOCK4 = 0x05C4;
    public const int DUALSENSE = 0x0CE6;

    public const int DUALSHOCK4_USB = 32;
    public const int DUALSENSE_USB = 64;
    public const int BLUETOOTH = 547;

    #endregion

    #region Properties & Fields

    private readonly List<byte[]> _reports = [];

    /// <summary>
    /// Gets the reports written so far.
    /// </summary>
    public byte[][] Reports => Read(() => _reports.ToArray());

    /// <summary>
    /// Gets or sets a value indicating whether another application opened the controller exclusively, so it cannot be opened.
    /// </summary>
    public bool IsOpenedExclusively { get; set; }

    #endregion

    #region Methods

    protected override DeviceStream OpenDeviceDirectly(OpenConfiguration openConfig)
    {
        if (IsOpenedExclusively) throw new UnauthorizedAccessException("Another application opened the controller exclusively.");

        return base.OpenDeviceDirectly(openConfig);
    }

    protected override void Receive(byte[] report, Queue<byte[]> answers) => _reports.Add(report);

    #endregion
}
