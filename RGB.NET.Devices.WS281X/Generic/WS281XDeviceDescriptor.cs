using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X;

/// <summary>
/// Represents the description of a LED-stripe on a channel of a WS281X-controller.
/// </summary>
/// <remarks>
/// The hardware key is the address and the channel, for example "port:COM3:1" or "address:ledcontroller.local:2".
/// </remarks>
// ReSharper disable once InconsistentNaming
public sealed record WS281XDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the definition of the controller.
    /// </summary>
    public WS281XDeviceDefinition Definition { get; }

    /// <summary>
    /// Gets the serial port or host name of the controller.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the channel of the controller the stripe is attached to. For Bitwizard-controllers it's the pin.
    /// </summary>
    public int Channel { get; }

    /// <summary>
    /// Gets the number of LEDs of the stripe.
    /// </summary>
    public int LedCount { get; }

    /// <summary>
    /// Gets the controller the stripe is attached to.
    /// </summary>
    internal WS281XController Controller { get; }

    #endregion

    #region Constructors

    internal WS281XDeviceDescriptor(string provider, WS281XController controller, WS281XChannel channel)
        : base(new DeviceId(provider, $"{controller.Definition.ConnectionKey}:{channel.Channel}"), RGBDeviceType.LedStripe,
               controller.Definition.Manufacturer ?? controller.Definition.DefaultManufacturer, controller.Definition.Model ?? controller.Definition.DefaultModel)
    {
        this.Controller = controller;
        this.Definition = controller.Definition;
        this.Address = controller.Definition.Address;
        this.Channel = channel.Channel;
        this.LedCount = channel.LedCount;

        // a stripe with another number of LEDs gets a new device
        LedSignature = LedSetSignature.From([.. Enumerable.Range(0, LedCount).Select(x => LedId.LedStripe1 + x)]);
    }

    #endregion
}
