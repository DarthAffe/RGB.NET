using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.CoolerMaster;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Cooler Master-device.
/// </summary>
/// <remarks>
/// The SDK addresses every device by its index and has one index per model, so the hardware key is the index, like "model:CK550".
/// </remarks>
public sealed record CoolerMasterDeviceDescriptor : DeviceDescriptor
{
    #region Constants

    private static readonly FrozenDictionary<CoolerMasterDevicesIndexes, DeviceKind> KINDS = new (CoolerMasterDevicesIndexes index, DeviceKind kind)[]
    {
        (CoolerMasterDevicesIndexes.MasterKeys_L, new DeviceKind(RGBDeviceType.Keyboard, "MasterKeys Pro L")),
        (CoolerMasterDevicesIndexes.MasterKeys_S, new DeviceKind(RGBDeviceType.Keyboard, "MasterKeys Pro S")),
        (CoolerMasterDevicesIndexes.MasterKeys_L_White, new DeviceKind(RGBDeviceType.Keyboard, "MasterKeys Pro L White")),
        (CoolerMasterDevicesIndexes.MasterKeys_M_White, new DeviceKind(RGBDeviceType.Keyboard, "MasterKeys Pro M White")),
        (CoolerMasterDevicesIndexes.MasterMouse_L, new DeviceKind(RGBDeviceType.Mouse, "MasterMouse Pro L")),
        (CoolerMasterDevicesIndexes.MasterMouse_S, new DeviceKind(RGBDeviceType.Mouse, "MasterMouse S")),
        (CoolerMasterDevicesIndexes.MasterKeys_M, new DeviceKind(RGBDeviceType.Keyboard, "MasterKeys Pro M")),
        (CoolerMasterDevicesIndexes.MasterKeys_S_White, new DeviceKind(RGBDeviceType.Keyboard, "MasterKeys Pro S White")),
        (CoolerMasterDevicesIndexes.MM520, new DeviceKind(RGBDeviceType.Mouse, "MM520")),
        (CoolerMasterDevicesIndexes.MM530, new DeviceKind(RGBDeviceType.Mouse, "MM530")),
        (CoolerMasterDevicesIndexes.MasterKeys_MK750, new DeviceKind(RGBDeviceType.Keyboard, "MasterKeys MK750")),
        (CoolerMasterDevicesIndexes.CK372, new DeviceKind(RGBDeviceType.Keyboard, "CK372")),
        (CoolerMasterDevicesIndexes.CK550, new DeviceKind(RGBDeviceType.Keyboard, "CK550")),
        (CoolerMasterDevicesIndexes.CK551, new DeviceKind(RGBDeviceType.Keyboard, "CK551")),
        (CoolerMasterDevicesIndexes.MM830, new DeviceKind(RGBDeviceType.Mouse, "MM830")),
        (CoolerMasterDevicesIndexes.CK530, new DeviceKind(RGBDeviceType.Keyboard, "CK530")),
        (CoolerMasterDevicesIndexes.MK850, new DeviceKind(RGBDeviceType.Keyboard, "MK850")),
        (CoolerMasterDevicesIndexes.SK630, new DeviceKind(RGBDeviceType.Keyboard, "SK630")),
        (CoolerMasterDevicesIndexes.SK650, new DeviceKind(RGBDeviceType.Keyboard, "SK650")),
        (CoolerMasterDevicesIndexes.SK621, new DeviceKind(RGBDeviceType.Keyboard, "SK621")),
        (CoolerMasterDevicesIndexes.MK730, new DeviceKind(RGBDeviceType.Keyboard, "MK730"))
    }.ToFrozenDictionary(x => x.index, x => x.kind);

    /// <summary>
    /// Gets the indexes of all supported devices in ascending order.
    /// </summary>
    internal static ImmutableArray<CoolerMasterDevicesIndexes> SupportedDevices { get; } = [.. KINDS.Keys.Order()];

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the index the SDK uses for the device.
    /// </summary>
    public CoolerMasterDevicesIndexes DeviceIndex { get; }

    /// <summary>
    /// Gets the physical layout of a keyboard as reported by the SDK.
    /// </summary>
    /// <remarks>
    /// It is <see cref="CoolerMasterPhysicalKeyboardLayout.UNINIT"/> for mice.
    /// </remarks>
    public CoolerMasterPhysicalKeyboardLayout PhysicalLayout { get; }

    /// <summary>
    /// Gets the positions of the LEDs in the color matrix of the SDK.
    /// </summary>
    /// <remarks>
    /// <c>null</c> if there is no mapping for the device in its layout.
    /// </remarks>
    internal LedMapping<(int row, int column)>? LedMapping { get; }

    #endregion

    #region Constructors

    private CoolerMasterDeviceDescriptor(string provider, CoolerMasterDevicesIndexes deviceIndex, DeviceKind kind, CoolerMasterPhysicalKeyboardLayout physicalLayout)
        : base(new DeviceId(provider, $"model:{deviceIndex}"), kind.DeviceType, "Cooler Master", kind.Model)
    {
        this.DeviceIndex = deviceIndex;
        this.PhysicalLayout = physicalLayout;

        LedMapping = kind.DeviceType == RGBDeviceType.Keyboard
                         ? CoolerMasterKeyboardLedMappings.Get(deviceIndex, physicalLayout)
                         : CoolerMasterMouseLedMappings.Get(deviceIndex);

        // An unknown layout does not replace a known one
        if (LedMapping != null)
            LedSignature = LedSetSignature.From([.. LedMapping.LedIds]);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the type of the device with the specified index.
    /// </summary>
    /// <param name="deviceIndex">The index of the device.</param>
    /// <returns>The type, <see cref="RGBDeviceType.None"/> if the index is not supported.</returns>
    internal static RGBDeviceType GetDeviceType(CoolerMasterDevicesIndexes deviceIndex)
        => KINDS.TryGetValue(deviceIndex, out DeviceKind? kind) ? kind.DeviceType : RGBDeviceType.None;

    /// <summary>
    /// Describes the device with the specified index.
    /// </summary>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="deviceIndex">The index of the device.</param>
    /// <param name="physicalLayout">The physical layout of a keyboard as reported by the SDK.</param>
    /// <returns>The description, <c>null</c> if the index is not supported.</returns>
    internal static CoolerMasterDeviceDescriptor? Describe(string provider, CoolerMasterDevicesIndexes deviceIndex, CoolerMasterPhysicalKeyboardLayout physicalLayout = CoolerMasterPhysicalKeyboardLayout.UNINIT)
        => KINDS.TryGetValue(deviceIndex, out DeviceKind? kind) ? new CoolerMasterDeviceDescriptor(provider, deviceIndex, kind, physicalLayout) : null;

    #endregion

    #region Types

    /// <summary>
    /// Represents a kind of device the SDK supports.
    /// </summary>
    /// <param name="DeviceType">The type of the device.</param>
    /// <param name="Model">The model of the device.</param>
    private sealed record DeviceKind(RGBDeviceType DeviceType, string Model);

    #endregion
}
