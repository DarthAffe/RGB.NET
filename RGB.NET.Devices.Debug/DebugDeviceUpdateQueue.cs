using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Debug;

internal sealed class DebugDeviceUpdateQueue(DeviceUpdateLoop loop, DebugDeviceState state) : UpdateQueue<LedId>(loop)
{
    #region Methods

    protected override UpdateResult Update(in UpdateBatch<LedId> batch) => state.Write(in batch);

    #endregion
}
