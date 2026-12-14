using System;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Wooting-device, as reported by the native SDK or the gRPC-service.
/// </summary>
public abstract record WootingDeviceDescriptor : DeviceDescriptor
{
    #region Constants

    private const string MANUFACTURER = "Wooting";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the type of the device as reported by Wooting.
    /// </summary>
    public WootingDeviceType WootingDeviceType { get; }

    /// <summary>
    /// Gets the physical layout of the device as reported by Wooting.
    /// </summary>
    public WootingLayoutType PhysicalLayout { get; }

    /// <summary>
    /// Gets the positions of the LEDs in the color matrix.
    /// </summary>
    /// <remarks>
    /// <c>null</c> if the type of the device is not supported.
    /// </remarks>
    internal LedMapping<(int row, int column)>? LedMapping { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WootingDeviceDescriptor"/> class.
    /// </summary>
    /// <param name="id">The id of the device.</param>
    /// <param name="model">The model as reported by Wooting, like "Wooting Two HE".</param>
    /// <param name="wootingDeviceType">The type of the device as reported by Wooting.</param>
    /// <param name="physicalLayout">The physical layout of the device as reported by Wooting.</param>
    private protected WootingDeviceDescriptor(DeviceId id, string model, WootingDeviceType wootingDeviceType, WootingLayoutType physicalLayout)
        : base(id, GetDeviceType(wootingDeviceType), MANUFACTURER, model)
    {
        this.WootingDeviceType = wootingDeviceType;
        this.PhysicalLayout = physicalLayout;

        LedMapping = WootingLedMappings.Get(wootingDeviceType);
        if (LedMapping != null)
            LedSignature = LedSetSignature.From([.. LedMapping.LedIds]);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the type of the specified Wooting-device.
    /// </summary>
    /// <remarks>
    /// Unknown types are treated as keyboards. They are reported as unsupported when they are created.
    /// </remarks>
    /// <param name="wootingDeviceType">The type of the device as reported by Wooting.</param>
    /// <returns>The type.</returns>
    internal static RGBDeviceType GetDeviceType(WootingDeviceType wootingDeviceType)
        => wootingDeviceType == WootingDeviceType.Keypad3Keys ? RGBDeviceType.Keypad : RGBDeviceType.Keyboard;

    /// <summary>
    /// Gets the model without the "Wooting" every model starts with.
    /// </summary>
    /// <remarks>
    /// It is used for the name of the device.
    /// </remarks>
    /// <returns>The short model.</returns>
    internal string GetShortModel()
    {
        string model = Model.StartsWith(MANUFACTURER, StringComparison.OrdinalIgnoreCase) ? Model[MANUFACTURER.Length..].Trim() : Model;
        return model.Length == 0 ? Model : model;
    }

    #endregion
}
