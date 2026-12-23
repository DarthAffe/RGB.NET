namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents what the <see cref="DeviceReconciler{TDescriptor}"/> needs from its provider.
/// </summary>
/// <typeparam name="TDescriptor">The type of the descriptors of the devices.</typeparam>
internal interface IReconciledProvider<TDescriptor> : IRGBDeviceProvider
    where TDescriptor : DeviceDescriptor
{
    #region Methods

    /// <summary>
    /// Creates the device for the specified descriptor.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <returns>The device.</returns>
    RGBDevice CreateDevice(TDescriptor descriptor);

    /// <summary>
    /// Lets a disconnected device use the hardware described by the specified descriptor.
    /// </summary>
    /// <param name="device">The disconnected device.</param>
    /// <param name="descriptor">The description of the hardware.</param>
    /// <returns><c>true</c> if the device uses the hardware now; otherwise, <c>false</c>.</returns>
    bool TryRebind(RGBDevice device, TDescriptor descriptor);

    /// <summary>
    /// Adds a problem to the result of the running start, if there is one.
    /// </summary>
    /// <param name="problem">The problem.</param>
    void AddStartProblem(ProviderProblem problem);

    /// <summary>
    /// Ends the running start, called after the first snapshot of a session is applied.
    /// </summary>
    void CompleteStart();

    /// <summary>
    /// Raises <see cref="IRGBDeviceProvider.DevicesChanged"/>.
    /// </summary>
    /// <param name="args">The arguments of the event.</param>
    void RaiseDevicesChanged(DevicesChangedEventArgs args);

    /// <summary>
    /// Raises <see cref="IRGBDeviceProvider.DeviceConnectionChanged"/>.
    /// </summary>
    /// <param name="args">The arguments of the event.</param>
    void RaiseDeviceConnectionChanged(DeviceConnectionChangedEventArgs args);

    #endregion
}
