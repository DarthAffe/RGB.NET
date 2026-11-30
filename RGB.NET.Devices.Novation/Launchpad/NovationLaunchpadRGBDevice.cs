using RGB.NET.Core;

namespace RGB.NET.Devices.Novation;

/// <inheritdoc cref="NovationRGBDevice{TDeviceInfo}" />
/// <summary>
/// Represents a Novation launchpad.
/// </summary>
public sealed class NovationLaunchpadRGBDevice : NovationRGBDevice<NovationLaunchpadRGBDeviceInfo>, ILedMatrix
{
    #region Constants

    private const float BUTTON_SIZE = 20;

    #endregion

    #region Properties & Fields

    private readonly LaunchpadLayout _layout;

    #endregion

    #region Constructors

    internal NovationLaunchpadRGBDevice(NovationDeviceDescriptor descriptor, string deviceName, MidiUpdateQueue queue)
        : base(descriptor, new NovationLaunchpadRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._layout = descriptor.Layout;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// The LEDs are placed in the grid of the buttons.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        foreach ((LedId id, _, int x, int y) in _layout.Leds)
            leds.Add(id, new Point(BUTTON_SIZE * x, BUTTON_SIZE * y), new Size(BUTTON_SIZE));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out NovationLedKey key) => _layout.Mapping.TryGetValue(id, out key);

    #endregion
}
