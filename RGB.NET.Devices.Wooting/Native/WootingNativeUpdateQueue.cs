using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Wooting.Native;

/// <summary>
/// Represents the update-queue performing updates for Wooting devices through the native SDK.
/// </summary>
/// <remarks>
/// The changed LEDs are written into the color buffer of the queue and the whole buffer is sent in one call.
/// </remarks>
internal sealed class WootingNativeUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly _WootingSDK _sdk;
    private readonly byte[] _colors = new byte[_WootingSDK.COLOR_BUFFER_SIZE];

    private volatile Binding _binding;

    /// <summary>
    /// Gets the index of the device in the SDK.
    /// </summary>
    internal byte DeviceIndex => _binding.DeviceIndex;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WootingNativeUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="sdk">The SDK used to write the LEDs.</param>
    /// <param name="descriptor">The description of the device, its index is only written while its session is the current one.</param>
    internal WootingNativeUpdateQueue(DeviceUpdateLoop loop, _WootingSDK sdk, WootingNativeDeviceDescriptor descriptor)
        : base(loop)
    {
        this._sdk = sdk;
        this._binding = new Binding(descriptor.DeviceIndex, descriptor.Session);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Lets the queue write the device of the specified description from now on.
    /// </summary>
    /// <remarks>
    /// The session is the one the description is from, not the current one, so a description of an older session is never written to another device.
    /// </remarks>
    /// <param name="descriptor">The description of the device.</param>
    internal void Bind(WootingNativeDeviceDescriptor descriptor) => _binding = new Binding(descriptor.DeviceIndex, descriptor.Session);

    /// <summary>
    /// Restores the colors the device had before it was written, if its index is from the current session.
    /// </summary>
    internal void Reset()
    {
        Binding binding = _binding;
        _sdk.Reset(binding.DeviceIndex, binding.Session);
    }

    /// <summary>
    /// Reads the index of the profile that is active on the device, if its index is from the current session.
    /// </summary>
    /// <param name="profile">The index of the profile.</param>
    /// <returns><c>true</c> if the profile was read; otherwise, <c>false</c>.</returns>
    internal bool TryGetProfile(out int profile)
    {
        Binding binding = _binding;
        return _sdk.TryGetProfile(binding.DeviceIndex, binding.Session, out profile);
    }

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
        {
            int offset = update.Key * 3;
            Color color = update.Color;
            _colors[offset] = color.R8;
            _colors[offset + 1] = color.G8;
            _colors[offset + 2] = color.B8;
        }

        // A failed write closes every device in the SDK, this one is retried with its new index or departs
        Binding binding = _binding;
        return _sdk.Write(binding.DeviceIndex, binding.Session, _colors) ? UpdateResult.Ok : UpdateResult.Retry;
    }

    /// <inheritdoc />
    protected override void OnDisposed() => Reset();

    #endregion

    private sealed record Binding(byte DeviceIndex, int Session);
}
