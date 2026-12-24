using System;
using System.Collections.Immutable;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.OpenRGB;

/// <summary>
/// Represents a controller of the connected OpenRGB server.
/// </summary>
/// <remarks>
/// It holds the colors of all its LEDs, which are sent once per update pass.
/// The colors are only written and sent on the thread of the update-loop. LEDs no device sets, like the ones of zones that are filtered out, keep the color the server reports.
/// The server addresses controllers by their index in its list, which changes with the list, so the index is updated with every enumeration.
/// </remarks>
internal sealed class OpenRGBController
{
    #region Constants

    private const string DIRECT_MODE = "Direct";

    #endregion

    #region Properties & Fields

    private readonly byte[] _packet;
    private bool _isDirty;

    // The LEDs set by a device, the others follow the server
    private readonly bool[] _isSet;
    private OpenRGBControllerData? _reported;

    private readonly int _directModeIndex;
    private readonly ImmutableArray<byte> _directModeData;
    private volatile bool _isDirectModeActive;

    /// <summary>
    /// Gets the key the controller is known by on the server.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Gets the number of LEDs.
    /// </summary>
    public int LedCount { get; }

    /// <summary>
    /// Gets a bool indicating whether the controller has a mode to set every LED directly.
    /// </summary>
    public bool HasDirectMode => _directModeIndex >= 0;

    /// <summary>
    /// Gets or sets the index of the controller on the server, -1 while it is unknown.
    /// </summary>
    public int Index
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenRGBController"/> class.
    /// </summary>
    /// <param name="key">The key the controller is known by on the server.</param>
    /// <param name="index">The index of the controller on the server.</param>
    /// <param name="data">The data of the controller.</param>
    public OpenRGBController(string key, int index, OpenRGBControllerData data)
    {
        this.Key = key;
        this.Index = index;
        this.LedCount = data.LedNames.Length;

        _packet = OpenRGBProtocol.CreateUpdateLedsPacket(LedCount);
        _isSet = new bool[LedCount];
        _reported = data;

        _directModeIndex = FindDirectMode(data);
        if (_directModeIndex >= 0)
            _directModeData = data.Modes[_directModeIndex].Data;

        _isDirectModeActive = (_directModeIndex >= 0) && (data.ActiveMode == _directModeIndex);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the index of the mode setting every LED directly.
    /// </summary>
    /// <param name="data">The data of the controller.</param>
    /// <returns>The index of the mode, -1 if there is none.</returns>
    public static int FindDirectMode(OpenRGBControllerData data)
    {
        for (int i = 0; i < data.Modes.Length; i++)
            if (data.Modes[i].Name == DIRECT_MODE)
                return i;

        return -1;
    }

    /// <summary>
    /// Gets a bool indicating whether the specified data describes the same LEDs and modes.
    /// </summary>
    /// <remarks>
    /// If it does, this controller can be kept.
    /// </remarks>
    /// <param name="data">The data of the controller.</param>
    /// <returns><c>true</c> if the LED count and the direct mode are the same; otherwise, <c>false</c>.</returns>
    public bool Matches(OpenRGBControllerData data) => (data.LedNames.Length == LedCount) && (FindDirectMode(data) == _directModeIndex);

    /// <summary>
    /// Sets the color of a LED.
    /// </summary>
    /// <remarks>
    /// It is sent with the next <see cref="Flush"/>.
    /// </remarks>
    /// <param name="led">The index of the LED in the controller.</param>
    /// <param name="color">The color.</param>
    public void SetColor(int led, Color color)
    {
        if ((uint)led >= (uint)LedCount) return;

        OpenRGBProtocol.SetLedColor(_packet, led, color);
        _isSet[led] = true;
        _isDirty = true;
    }

    /// <summary>
    /// Updates the colors of the LEDs no device sets.
    /// </summary>
    /// <remarks>
    /// They are sent with the next <see cref="Flush"/> that sends the colors of a device. Can be called on any thread.
    /// </remarks>
    /// <param name="data">The data of the controller.</param>
    public void UpdateReportedColors(OpenRGBControllerData data) => Volatile.Write(ref _reported, data);

    private void ApplyReportedColors()
    {
        if (Interlocked.Exchange(ref _reported, null) is not { } data) return;

        ReadOnlySpan<byte> colors = data.Colors.AsSpan();
        int count = Math.Min(LedCount, colors.Length / 4);
        for (int led = 0; led < count; led++)
            if (!_isSet[led])
                OpenRGBProtocol.SetLedColor(_packet, led, colors.Slice(led * 4, 4));
    }

    /// <summary>
    /// Sends all colors with the next <see cref="Flush"/>, even if none changed.
    /// </summary>
    public void MarkDirty() => _isDirty = true;

    /// <summary>
    /// Sends the colors if any changed.
    /// </summary>
    /// <remarks>
    /// They stay pending while the index is unknown.
    /// </remarks>
    /// <param name="client">The client connected to the server.</param>
    public void Flush(OpenRGBClient client)
    {
        int index = Index;
        if (!_isDirty || (index < 0)) return;

        ApplyReportedColors();
        OpenRGBProtocol.SetDeviceIndex(_packet, (uint)index);
        if (client.TrySendPacket(_packet))
            _isDirty = false;
    }

    /// <summary>
    /// Activates the direct mode to make the server show the colors that are sent.
    /// </summary>
    /// <remarks>
    /// Without <paramref name="force"/> it is only sent if the controller is not known to be in it.
    /// </remarks>
    /// <param name="client">The client connected to the server.</param>
    /// <param name="force">A bool indicating whether it is sent even if the server reported the direct mode as active, like after a device lost power.</param>
    public void ActivateDirectMode(OpenRGBClient client, bool force = false)
    {
        int index = Index;
        if ((_isDirectModeActive && !force) || !HasDirectMode || (index < 0)) return;

        client.Send((uint)index, OpenRGBCommand.UpdateMode, OpenRGBProtocol.CreateUpdateModeData(_directModeIndex, _directModeData.AsSpan()));
        _isDirectModeActive = true;
    }

    #endregion
}

/// <summary>
/// Represents where a device writes its colors to.
/// </summary>
/// <remarks>
/// It changes when the server reports another index or LED offset for the device.
/// </remarks>
internal sealed class OpenRGBBinding
{
    #region Properties & Fields

    private volatile Target _target;

    /// <summary>
    /// Gets the controller and the index of the first LED of the device in it.
    /// </summary>
    public Target Current => _target;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenRGBBinding"/> class.
    /// </summary>
    /// <param name="controller">The controller of the device.</param>
    /// <param name="ledOffset">The index of the first LED of the device in the controller.</param>
    public OpenRGBBinding(OpenRGBController controller, int ledOffset)
    {
        _target = new Target(controller, ledOffset);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Points the binding to the specified controller and offset.
    /// </summary>
    /// <param name="controller">The controller of the device.</param>
    /// <param name="ledOffset">The index of the first LED of the device in the controller.</param>
    /// <returns><c>true</c> if the target changed; otherwise, <c>false</c>.</returns>
    public bool Update(OpenRGBController controller, int ledOffset)
    {
        Target target = _target;
        if ((target.Controller == controller) && (target.LedOffset == ledOffset)) return false;

        _target = new Target(controller, ledOffset);
        return true;
    }

    #endregion

    /// <summary>
    /// Represents the controller of a device and the index of the first LED of the device in it.
    /// </summary>
    /// <param name="Controller">The controller.</param>
    /// <param name="LedOffset">The index of the first LED of the device in the controller.</param>
    public sealed record Target(OpenRGBController Controller, int LedOffset);
}
